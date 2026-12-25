using ClosedXML.Excel;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using ProductionPlanningSystem.Models;
using ProductionPlanningSystem.Models.ViewModels;
using ProductionPlanningSystem.Services;
using System.Data;
using System.Globalization;
using System.IO;
using System.Net.Http;
using ApiModel = ProductionPlanningSystem.Models.TargetApiData;

namespace ProductionPlanningSystem.Controllers
{
    [Authorize]
    public class ProductionController : Controller
    {
        private readonly string _connectionString;
        private readonly IFtpService _ftpService;
        private readonly ILogger<ProductionController> _logger;
        private readonly IInventoryService _inventoryService;

        public ProductionController(
            IConfiguration configuration,
            IFtpService ftpService,
            ILogger<ProductionController> logger,
            IInventoryService inventoryService
        )
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection") ??
                                throw new ArgumentNullException("DefaultConnection");
            _ftpService = ftpService;
            _logger = logger;
            _inventoryService = inventoryService;
        }

        public async Task<IActionResult> Index(string statusFilter = "", DateTime? startDate = null, DateTime? endDate = null, string searchPO = "", string searchCustomer = "", string searchItemNo = "", int? filterYear = null, int? filterMonth = null, DateTime? searchDate = null, int? historicalUploadId = null)
        {
            ViewBag.SelectedYear = filterYear;
            ViewBag.SelectedMonth = filterMonth;
            ViewBag.SearchItemNo = searchItemNo;
            DateTime fStart = startDate ?? DateTime.Today;
            DateTime fEnd = endDate ?? DateTime.Today.AddDays(7);
            var displayDates = new List<DateTime>();
            for (var dt = fStart.Date; dt <= fEnd.Date; dt = dt.AddDays(1))
            {
                displayDates.Add(dt);
            }
            ViewBag.DisplayDates = displayDates;

            using var connection = new SqlConnection(_connectionString);

            var allUploadHistory = (await connection.QueryAsync<UploadHistory>(
                "SELECT Id, FileName, UploadDate, UploadedBy FROM UploadHistory WHERE Status LIKE 'Success%' ORDER BY UploadDate DESC")).ToList();
            ViewBag.AllUploadHistory = allUploadHistory;

            int? latestBatchId = allUploadHistory.FirstOrDefault()?.Id;
            ViewBag.LatestBatchId = latestBatchId;

            UploadHistory selectedBatch = historicalUploadId.HasValue
                ? allUploadHistory.FirstOrDefault(x => x.Id == historicalUploadId.Value)
                : allUploadHistory.FirstOrDefault();

            ViewBag.LastUploadInfo = selectedBatch;
            ViewBag.CurrentUploadId = selectedBatch?.Id;
            ViewBag.IsLatestBatch = (selectedBatch?.Id == latestBatchId);

            var uniqueStatuses = await connection.QueryAsync<string>("SELECT DISTINCT Status FROM ProductionPlan ORDER BY Status");
            ViewBag.UniqueStatuses = uniqueStatuses;

            string sqlPlan = "SELECT * FROM ProductionPlan WHERE 1=1";
            var planParams = new DynamicParameters();
            if (filterYear.HasValue)
            {
                sqlPlan += " AND YEAR(StartingDate) = @Year";
                planParams.Add("Year", filterYear.Value);
            }
            if (filterMonth.HasValue)
            {
                sqlPlan += " AND MONTH(StartingDate) = @Month";
                planParams.Add("Month", filterMonth.Value);
            }
            if (!string.IsNullOrEmpty(searchItemNo))
            {
                sqlPlan += " AND ItemNo LIKE @ItemNo";
                planParams.Add("ItemNo", $"%{searchItemNo}%");
            }

            if (!string.IsNullOrEmpty(statusFilter))
            {
                sqlPlan += " AND Status = @Status";
                planParams.Add("Status", statusFilter);
            }

            if (!string.IsNullOrEmpty(searchPO))
            {
                sqlPlan += " AND ProdOrderNo LIKE @PO";
                planParams.Add("PO", $"%{searchPO}%");
            }
            if (!string.IsNullOrEmpty(searchCustomer))
            {
                sqlPlan += " AND CustomerNo LIKE @Cust";
                planParams.Add("Cust", $"%{searchCustomer}%");
            }

            if (selectedBatch != null)
            {
                sqlPlan += " AND UploadHistoryId = @BatchId";
                planParams.Add("BatchId", selectedBatch.Id);
            }
            else
            {
                sqlPlan += " AND 1=0";
            }
            sqlPlan += " ORDER BY StartingDate ASC, ProdOrderNo ASC";
            var plans = await connection.QueryAsync<ProductionPlan>(sqlPlan, planParams);

            string sqlSchedule = @"
        SELECT ps.Id, ps.LineUsed, ps.ProdOrderNo, ps.ItemNo, ps.Quantity,
               ps.StartDate AS DatePlan, ps.FinishDate, ps.StartTime,
               pp.CustomerNo, pp.FinishedQuantity, pp.RemainingQuantity,
               pp.ComponentCount, ps.KittingScheduleDate as KittingDate, ps.Remarks
        FROM PlanningSchedule ps
        INNER JOIN ProductionPlan pp ON ps.ProductionPlanId = pp.Id
        WHERE ps.StartDate <= @EndDate AND ps.FinishDate >= @StartDate";

            sqlSchedule += " ORDER BY ps.LineUsed, ps.StartDate ASC, ps.StartTime ASC";

            var rawSchedules = (await connection.QueryAsync<SMTLineScheduleViewModel>(sqlSchedule,
                                new { StartDate = fStart, EndDate = fEnd })).ToList();

            var alertMessages = new List<string>();
            bool showAlert = false;
            var kittingGroups = rawSchedules.Where(x => x.ComponentCount <= 500).GroupBy(x => x.KittingDate.Date);
            foreach (var group in kittingGroups)
            {
                if (group.Select(g => g.ProdOrderNo).Distinct().Count() > 1)
                {
                    showAlert = true;
                    alertMessages.Add($"[Capacity] {group.Key:dd/MM/yyyy}: {group.Select(g => g.ProdOrderNo).Distinct().Count()} PO terdeteksi. Melebihi kapasitas kitting harian!");
                }
            }
            var apiProcessingTasks = rawSchedules.Select(async item =>
            {
                var uphConfig = await GetItemUPHConfiguration(item.ItemNo);
                int masterUph = uphConfig.UphCombined > 0 ? uphConfig.UphCombined : 100;
                using (var connection = new Microsoft.Data.SqlClient.SqlConnection(_connectionString))
                {
                    var sideStats = await connection.QueryFirstOrDefaultAsync<dynamic>(@"
            SELECT
                SUM(CASE WHEN SIDE = 'TOP' THEN AGSOUTPUT ELSE 0 END) as TopOut,
                SUM(CASE WHEN SIDE IN ('BOT', 'BOTTOM') THEN AGSOUTPUT ELSE 0 END) as BotOut,
                COUNT(DISTINCT SIDE) as SideCount
            FROM MESData
            WHERE WORKORDER = @PO AND PROJECTNO = @Item",
                        new { PO = item.ProdOrderNo, Item = item.ItemNo });

                    int topOut = (int)(sideStats?.TopOut ?? 0);
                    int botOut = (int)(sideStats?.BotOut ?? 0);
                    int sideCount = (int)(sideStats?.SideCount ?? 0);

                    item.TopOutput = topOut;
                    item.BotOutput = botOut;
                    item.SideType = (sideCount > 1) ? "2-Sides Detected" : "1-Side";
                }
                int totalOutputOverall = 0;
                try
                {

                    totalOutputOverall = await GetTotalOutputAccumulative(item.ProdOrderNo, item.DatePlan, DateTime.Now, item.CustomerNo, item.ItemNo);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning("API Fail {PO}: {Msg}", item.ProdOrderNo, ex.Message);
                }
                item.RemainingQuantity = item.Quantity - (item.FinishedQuantity + totalOutputOverall);
                if (item.RemainingQuantity < 0) item.RemainingQuantity = 0;

                item.TotalHours = (item.RemainingQuantity > 0 && masterUph > 0) ? (decimal)Math.Ceiling((double)item.RemainingQuantity / masterUph) : 0;

                DateTime planStartCombined = item.DatePlan.Date.Add(TimeSpan.Parse(item.StartTime));
                item.ActualStartDate = planStartCombined;
                item.FinishDate = planStartCombined.AddMinutes((double)(item.TotalHours * 60));
                if (item.RemainingQuantity > 0 && DateTime.Now > planStartCombined)
                {

                    item.FinishDate = CalculateFinishDateWithWorkHours(DateTime.Now, item.TotalHours);

                    using (var conn = new SqlConnection(_connectionString))
                    {
                        var lastOut = await conn.ExecuteScalarAsync<int?>(
                            "SELECT TOP 1 AGSOUTPUT FROM MESData WHERE WORKORDER = @PO ORDER BY START DESC",
                            new { PO = item.ProdOrderNo });

                        if (lastOut == 0) item.Remarks = "STUCK/DOWNTIME: " + item.Remarks;
                    }
                }
                else
                {
                    item.FinishDate = CalculateFinishDateWithWorkHours(planStartCombined, item.TotalHours);
                }
                if (item.DatePlan.Date <= DateTime.Today.AddDays(2) && item.RemainingQuantity > 0)
                {
                    var invStatus = await _inventoryService.CheckKittingStatus(item.ItemNo, item.RemainingQuantity);
                    if (invStatus.Any(s => s.ShortageQty > 0))
                    {
                        item.KittingStatus = "Shortage";
                    }
                    else if (invStatus.Any(s => s.ComponentName == "DATA TIDAK DITEMUKAN"))
                    {
                        item.KittingStatus = "Unregistered";
                    }
                    else
                    {
                        item.KittingStatus = "Full Kit";
                    }
                }
                return item;
            });

            await Task.WhenAll(apiProcessingTasks);

            var smtDictionary = new Dictionary<string, List<SMTLineScheduleViewModel>>();
            for (int i = 1; i <= 6; i++)
            {
                string lineName = $"SMT Line {i}";
                var lineKey = $"L{i}";

                var originalLineData = rawSchedules
                    .Where(s => (s.LineUsed ?? "").Trim().EndsWith(i.ToString()) || s.LineUsed == lineKey)
                    .OrderBy(s => s.ActualStartDate).ThenBy(s => s.StartTime).ToList();

                var expandedLineData = new List<SMTLineScheduleViewModel>();

                foreach (var schedule in originalLineData)
                {
                    DateTime planStart = schedule.ActualStartDate;
                    DateTime actualFinish = planStart.AddMinutes((double)(schedule.TotalHours * 60));

                    DateTime current = planStart.Date;

                    while (current.Date <= actualFinish.Date)
                    {
                        if (current.Date >= fStart.Date && current.Date <= fEnd.Date)
                        {
                            expandedLineData.Add(new SMTLineScheduleViewModel
                            {
                                Id = schedule.Id,
                                LineUsed = schedule.LineUsed,
                                ProdOrderNo = schedule.ProdOrderNo,
                                ItemNo = schedule.ItemNo,
                                Quantity = schedule.Quantity,
                                FinishedQuantity = schedule.FinishedQuantity,
                                RemainingQuantity = schedule.RemainingQuantity,
                                DatePlan = current.Date,
                                ActualStartDate = planStart,
                                FinishDate = actualFinish,
                                TotalHours = schedule.TotalHours,
                                StartTime = schedule.StartTime,
                                CustomerNo = schedule.CustomerNo,
                                Remarks = schedule.Remarks
                            });
                        }
                        current = current.AddDays(1);
                    }
                }
                smtDictionary.Add(lineName, expandedLineData.OrderBy(x => x.ActualStartDate).ToList());
            }

            var viewModel = new ProductionIndexViewModel
            {
                ProductionPlans = plans,
                StatusFilter = statusFilter,
                FilterStartDate = fStart,
                FilterEndDate = fEnd,
                SmtLineSchedules = smtDictionary,
                ShowCapacityAlert = showAlert,
                AlertMessages = alertMessages
            };

            _ = Task.Run(() => SyncDatabaseWithMESData(rawSchedules));
            return View(viewModel);
        }

        [AllowAnonymous]
        public async Task<IActionResult> KittingSchedule()
        {
            using var connection = new SqlConnection(_connectionString);
            string sql = @"
        SELECT ps.Id, ps.ProdOrderNo, ps.ItemNo, ps.Quantity,
               ps.StartDate, ps.KittingScheduleDate, ps.ProductionPlanId, ps.Remarks
        FROM PlanningSchedule ps
        ORDER BY ps.KittingScheduleDate DESC";

            var data = (await connection.QueryAsync<KittingScheduleItem>(sql)).ToList();

            foreach (var item in data)
            {
                try
                {
                    var requirements = await _inventoryService.CheckKittingStatus(item.ItemNo, item.Quantity);
                    item.Shortages = requirements.Where(r => r.ShortageQty > 0).ToList();

                    if (!requirements.Any())
                    {
                        item.ActualKittingStatus = "Unregistered Project";
                    }
                    else if (item.Shortages.Any())
                    {
                        item.ActualKittingStatus = "Shortage";
                    }
                    else
                    {
                        item.ActualKittingStatus = "Full Kit";
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Inventory Check Failed");
                    item.ActualKittingStatus = "DB Error";
                }
            }
            return View(data);
        }

        [HttpGet]
        public IActionResult Upload()
        {
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Upload(UploadViewModel model)
        {
            _logger.LogInformation("Memulai proses Upload file: {FileName}", model.ExcelFile?.FileName);

            if (model.ExcelFile == null || model.ExcelFile.Length == 0)
            {
                ModelState.AddModelError("ExcelFile", "File tidak ditemukan.");
                return View(model);
            }

            var planList = new List<ProductionPlan>();
            string currentUserName = User.Identity?.Name ?? "Unknown";

            try
            {

                using (var stream = model.ExcelFile.OpenReadStream())
                using (var workbook = new XLWorkbook(stream))
                {

                    var worksheet = workbook.Worksheet(1);
                    var rows = worksheet.RangeUsed().RowsUsed().Skip(1);

                    foreach (var row in rows)
                    {

                        if (string.IsNullOrWhiteSpace(row.Cell(5).GetValue<string>())) continue;

                        DateTime? startingDate = null;
                        DateTime? releasedDate = null;
                        DateTime? dueDate = null;

                        if (row.Cell(3).TryGetValue(out DateTime sd)) startingDate = sd;
                        if (row.Cell(4).TryGetValue(out DateTime rd)) releasedDate = rd;
                        if (row.Cell(14).TryGetValue(out DateTime dd)) dueDate = dd;

                        int? componentCount = int.TryParse(row.Cell(10).Value.ToString(), out int comp) ? comp : (int?)null;

                        decimal qty = decimal.TryParse(row.Cell(11).Value.ToString(), out decimal q) ? q : 0;
                        decimal finishedQty = decimal.TryParse(row.Cell(12).Value.ToString(), out decimal fq) ? fq : 0;
                        decimal remainingQty = decimal.TryParse(row.Cell(13).Value.ToString(), out decimal rq) ? rq : 0;

                        planList.Add(new ProductionPlan
                        {
                            Planner = row.Cell(1).GetValue<string>(),
                            Status = row.Cell(2).GetValue<string>(),
                            StartingDate = startingDate,
                            ReleasedDate = releasedDate,
                            ProdOrderNo = row.Cell(5).GetValue<string>(),
                            ItemNo = row.Cell(6).GetValue<string>(),
                            Description = row.Cell(7).GetValue<string>(),
                            CustomerNo = row.Cell(8).GetValue<string>(),
                            PartRevision = row.Cell(9).GetValue<string>(),
                            ComponentCount = componentCount,
                            Quantity = Math.Round(qty, 0),
                            FinishedQuantity = Math.Round(finishedQty, 0),
                            RemainingQuantity = Math.Round(remainingQty, 0),
                            DueDate = dueDate,
                            NoOfDays = int.TryParse(row.Cell(15).Value.ToString(), out int days) ? days : 0,
                            UnitCost = decimal.TryParse(row.Cell(16).Value.ToString(), out decimal uc) ? uc : 0,
                            CostAmount = decimal.TryParse(row.Cell(17).Value.ToString(), out decimal ca) ? ca : 0,
                            UnitPrice = decimal.TryParse(row.Cell(18).Value.ToString(), out decimal up) ? up : 0,
                            KittingMaterialPercentage = decimal.TryParse(row.Cell(19).Value.ToString(), out decimal kmp) ? kmp : (decimal?)null
                        });
                    }
                }

                if (!planList.Any())
                {
                    ModelState.AddModelError("", "Tidak ada data valid dalam Excel.");
                    return View(model);
                }

                using (var connection = new SqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    using var transaction = connection.BeginTransaction();

                    try
                    {

                        string sqlInsertHistory = @"
                    INSERT INTO UploadHistory (FileName, UploadDate, UploadedBy, TotalRecords, Status)
                    OUTPUT INSERTED.Id
                    VALUES (@FileName, GETDATE(), @UploadedBy, @TotalRecords, 'Success')";

                        int historyId = await connection.QuerySingleAsync<int>(sqlInsertHistory, new
                        {
                            FileName = model.ExcelFile.FileName,
                            UploadedBy = currentUserName,
                            TotalRecords = planList.Count
                        }, transaction);

                        foreach (var plan in planList)
                        {
                            plan.UploadHistoryId = historyId;
                        }

                        string sqlInsertPlan = @"
                    INSERT INTO ProductionPlan (
                        Planner, Status, StartingDate, ReleasedDate, ProdOrderNo,
                        ItemNo, Description, CustomerNo, PartRevision, ComponentCount,
                        Quantity, FinishedQuantity, RemainingQuantity, DueDate,
                        NoOfDays, UnitCost, CostAmount, UnitPrice,
                        KittingMaterialPercentage, UploadHistoryId)
                    VALUES (
                        @Planner, @Status, @StartingDate, @ReleasedDate, @ProdOrderNo,
                        @ItemNo, @Description, @CustomerNo, @PartRevision, @ComponentCount,
                        @Quantity, @FinishedQuantity, @RemainingQuantity, @DueDate,
                        @NoOfDays, @UnitCost, @CostAmount, @UnitPrice,
                        @KittingMaterialPercentage, @UploadHistoryId)";

                        await connection.ExecuteAsync(sqlInsertPlan, planList, transaction);

                        transaction.Commit();
                        _logger.LogInformation("{Count} data berhasil diimport ke ProductionPlan.", planList.Count);
                    }
                    catch (Exception ex)
                    {
                        transaction.Rollback();
                        _logger.LogError(ex, "Gagal menyimpan data ke Database.");
                        throw new Exception("Gagal sinkronisasi Database: " + ex.Message);
                    }
                }

                try
                {
                    string uniqueFileName = $"ProductionPlan_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString().Substring(0, 8)}{Path.GetExtension(model.ExcelFile.FileName)}";
                    await _ftpService.UploadFileAsync(model.ExcelFile, uniqueFileName);
                }
                catch (Exception ftpEx)
                {
                    _logger.LogWarning(ftpEx, "Data DB sukses, namun gagal upload file ke FTP.");
                }

                TempData["SuccessMessage"] = "Data berhasil diperbarui (Replace All Success).";
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                _logger.LogCritical(ex, "Proses Upload GAGAL total.");
                ModelState.AddModelError("", $"Error: {ex.Message}");
                return View(model);
            }
        }

        [Authorize]
        public async Task<IActionResult> UploadHistory()
        {
            using var connection = new SqlConnection(_connectionString);
            var data = await connection.QueryAsync<UploadHistory>("SELECT * FROM UploadHistory ORDER BY UploadDate DESC");
            return View(data);
        }

        private async Task<ItemUPHConfiguration> GetItemUPHConfiguration(string itemNo, SqlConnection? connection = null, IDbTransaction? transaction = null)
        {
            bool isInternalConn = false;
            SqlConnection localConn;

            if (connection == null)
            {
                localConn = new SqlConnection(_connectionString);
                await localConn.OpenAsync();
                isInternalConn = true;
            }
            else
            {
                localConn = connection;
                if (localConn.State != ConnectionState.Open) await localConn.OpenAsync();
            }

            try
            {
                var configs = (await localConn.QueryAsync<ItemMaster>(
                    "SELECT * FROM ItemMaster WHERE ItemNo = @ItemNo",
                    new { ItemNo = itemNo },
                    transaction)).ToList();

                var config = new ItemUPHConfiguration
                {
                    ItemNo = itemNo,
                    UphTop = configs.FirstOrDefault(x => x.SMTSide.ToUpper() == "TOP")?.UPH ?? 0,
                    UphBottom = configs.FirstOrDefault(x => x.SMTSide.ToUpper() == "BOTTOM")?.UPH ?? 0,
                    DedicatedLines = configs.Select(x => x.SMTLine).Distinct().ToList()
                };

                if (config.UphTop > 0 && config.UphBottom > 0)
                    config.UphCombined = (config.UphTop + config.UphBottom) / 2;
                else
                    config.UphCombined = config.UphTop > 0 ? config.UphTop : config.UphBottom;

                return config;
            }
            finally
            {

                if (isInternalConn) await localConn.DisposeAsync();
            }
        }

        private decimal CalculateProductionHoursDecimal(decimal quantity, int uphAverage)
        {
            if (uphAverage <= 0) return 0;
            return Math.Round(quantity / (decimal)uphAverage, 2);
        }

        [HttpPost]
        [Authorize]
        public async Task<IActionResult> SavePlanning(PlanningDetailsViewModel model)
        {
            ModelState.Remove("Planner");
            ModelState.Remove("Description");
            ModelState.Remove("CustomerNo");
            ModelState.Remove("PartRevision");
            ModelState.Remove("Status");
            if (string.IsNullOrEmpty(model.Remarks)) ModelState.Remove("Remarks");

            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();
            var latestBatchId = await connection.QueryFirstOrDefaultAsync<int>(
                        "SELECT TOP 1 Id FROM UploadHistory WHERE Status LIKE 'Success%' ORDER BY UploadDate DESC");

            var targetPlan = await connection.QueryFirstOrDefaultAsync<ProductionPlan>(
                "SELECT UploadHistoryId, RemainingQuantity, ItemNo, ProdOrderNo FROM ProductionPlan WHERE Id = @Id",
                new { Id = model.Id });

            if (targetPlan == null)
                return Json(new { success = false, message = "Data Production Plan tidak ditemukan." });

            if (targetPlan.UploadHistoryId != latestBatchId)
                return Json(new { success = false, message = "Gagal: Anda hanya dapat mem-plan data dari History Upload terbaru." });

            model.RemainingQuantity = targetPlan.RemainingQuantity;
            decimal maxAllowed = Math.Round(model.RemainingQuantity, 2) + 0.01m;
            if (model.PlannedQuantity <= 0 || model.PlannedQuantity > maxAllowed)
            {
                ModelState.AddModelError("PlannedQuantity", "Quantity melebihi sisa sedia yang tersedia.");
            }

            if (!ModelState.IsValid)
            {
                model.UphConfig = await GetItemUPHConfiguration(targetPlan.ItemNo, connection);
                model.AllSMTLines = await GetAllSMTLinesInDb(connection);
                Response.StatusCode = 400;
                return PartialView("_PlanningDetailsPartial", model);
            }

            using var transaction = connection.BeginTransaction();
            try
            {
                var uphConfig = await GetItemUPHConfiguration(targetPlan.ItemNo, connection, transaction);
                if (uphConfig.UphCombined <= 0)
                {
                    if ((model.ManualUphTop ?? 0) > 0 || (model.ManualUphBottom ?? 0) > 0)
                    {
                        if ((model.ManualUphTop ?? 0) > 0)
                        {
                            await connection.ExecuteAsync(@"
                        INSERT INTO ItemMaster (ItemNo, SMTSide, SMTLine, UPH)
                        VALUES (@ItemNo, 'TOP', @Line, @UPH)",
                                new { ItemNo = targetPlan.ItemNo, Line = model.SuggestedLine, UPH = (int)model.ManualUphTop }, transaction);
                        }
                        if ((model.ManualUphBottom ?? 0) > 0)
                        {
                            await connection.ExecuteAsync(@"
                        INSERT INTO ItemMaster (ItemNo, SMTSide, SMTLine, UPH)
                        VALUES (@ItemNo, 'BOTTOM', @Line, @UPH)",
                                new { ItemNo = targetPlan.ItemNo, Line = model.SuggestedLine, UPH = (int)model.ManualUphBottom }, transaction);
                        }
                        decimal top = model.ManualUphTop ?? 0;
                        decimal bot = model.ManualUphBottom ?? 0;
                        uphConfig.UphCombined = (top > 0 && bot > 0) ? (int)(top + bot) / 2 : (int)(top > 0 ? top : bot);
                    }
                }

                if (uphConfig.UphCombined <= 0)
                    throw new Exception("UPH tidak valid. Mohon isi UPH Top atau Bottom.");
                var schedulesToInsert = new List<PlanningSchedule>();
                int DetermineShift(string timeStr, DayOfWeek day)
                {
                    if (TimeSpan.TryParse(timeStr, out TimeSpan st))
                    {
                        if (day == DayOfWeek.Saturday)
                        {
                            if (st >= new TimeSpan(7, 0, 0) && st < new TimeSpan(12, 0, 0)) return 1;
                            if (st >= new TimeSpan(12, 0, 0) && st < new TimeSpan(17, 0, 0)) return 2;
                            return 3;
                        }
                        else
                        {
                            if (st >= new TimeSpan(7, 0, 0) && st < new TimeSpan(15, 0, 0)) return 1;
                            if (st >= new TimeSpan(15, 0, 0) && st < new TimeSpan(23, 0, 0)) return 2;
                            return 3;
                        }
                    }
                    return 1;
                }

                if (model.PlanningType == "Full" || (model.PlanningType == "Partial" && (model.PartialDetails == null || model.PartialDetails.Count <= 1)))
                {
                    DateTime startDate = (model.PlanningType == "Partial" && model.PartialDetails?.Count == 1)
                                         ? model.PartialDetails[0].Date : model.SuggestedStartDate;

                    decimal qtyToPlan = (model.PlanningType == "Partial" && model.PartialDetails?.Count == 1)
                                         ? model.PartialDetails[0].Quantity : model.PlannedQuantity;

                    decimal totalHoursNeeded = Math.Round(qtyToPlan / (decimal)uphConfig.UphCombined, 2);

                    DateTime exactStart = startDate.Date.Add(TimeSpan.Parse(model.StartTime));
                    DateTime exactEnd = CalculateFinishDateWithWorkHours(exactStart, totalHoursNeeded, model.ShiftLimit);

                    int totalDays = (exactEnd.Date - exactStart.Date).Days + 1;

                    schedulesToInsert.Add(new PlanningSchedule
                    {
                        ProductionPlanId = model.Id,
                        ProdOrderNo = targetPlan.ProdOrderNo,
                        ItemNo = targetPlan.ItemNo,
                        Quantity = qtyToPlan,
                        LineUsed = model.SuggestedLine,
                        StartDate = startDate,
                        FinishDate = exactEnd.Date,
                        TotalHours = totalHoursNeeded,
                        TotalDays = totalDays,
                        StartShift = DetermineShift(model.StartTime, startDate.DayOfWeek),
                        StartTime = model.StartTime,
                        KittingDaysMinimal = model.KittingDaysMinimal,
                        KittingScheduleDate = startDate.AddDays(-model.KittingDaysMinimal),
                        Remarks = model.Remarks
                    });
                }
                else
                {
                    foreach (var detail in model.PartialDetails.OrderBy(d => d.Date))
                    {
                        if (detail.Quantity <= 0) continue;
                        decimal hours = Math.Round(detail.Quantity / (decimal)uphConfig.UphCombined, 2);
                        string rowStartTime = !string.IsNullOrEmpty(detail.StartTime) ? detail.StartTime : model.StartTime;
                        DateTime exactStart = detail.Date.Date.Add(TimeSpan.Parse(rowStartTime));
                        int rowShiftLimit = detail.ShiftLimit > 0 ? detail.ShiftLimit : model.ShiftLimit;
                        DateTime exactEnd = CalculateFinishDateWithWorkHours(exactStart, hours, rowShiftLimit);
                        int days = (exactEnd.Date - exactStart.Date).Days + 1;

                        schedulesToInsert.Add(new PlanningSchedule
                        {
                            ProductionPlanId = model.Id,
                            ProdOrderNo = targetPlan.ProdOrderNo,
                            ItemNo = targetPlan.ItemNo,
                            Quantity = detail.Quantity,
                            LineUsed = model.SuggestedLine,
                            StartDate = detail.Date,
                            FinishDate = exactEnd.Date,
                            TotalHours = hours,
                            TotalDays = days,
                            StartShift = DetermineShift(rowStartTime, detail.Date.DayOfWeek),
                            StartTime = rowStartTime,
                            KittingDaysMinimal = model.KittingDaysMinimal,
                            KittingScheduleDate = detail.Date.AddDays(-model.KittingDaysMinimal),
                            Remarks = model.Remarks
                        });
                    }
                }
                string sqlInsert = @"INSERT INTO PlanningSchedule (
                                ProductionPlanId, ProdOrderNo, ItemNo, Quantity, LineUsed,
                                StartDate, FinishDate, TotalHours, TotalDays,
                                KittingDaysMinimal, KittingScheduleDate, StartShift, StartTime, Remarks)
                             VALUES (
                                @ProductionPlanId, @ProdOrderNo, @ItemNo, @Quantity, @LineUsed,
                                @StartDate, @FinishDate, @TotalHours, @TotalDays,
                                @KittingDaysMinimal, @KittingScheduleDate, @StartShift, @StartTime, @Remarks)";

                await connection.ExecuteAsync(sqlInsert, schedulesToInsert, transaction);
                decimal totalPlannedInThisSession = schedulesToInsert.Sum(x => x.Quantity);
                decimal newRemaining = targetPlan.RemainingQuantity - totalPlannedInThisSession;
                if (newRemaining < 0) newRemaining = 0;

                string newStatus = (newRemaining <= 0) ? "Planned (Full)" : "Planned (Partial)";
                string logEntry = $"[{DateTime.Now:yyyy-MM-dd HH:mm}] Scheduled {model.PlanningType} for {totalPlannedInThisSession:N0} units. Remaining: {newRemaining:N0}";

                string sqlUpdatePlan = @"UPDATE ProductionPlan
                                 SET RemainingQuantity = @Rem,
                                     Status = @Stat,
                                     Remarks = ISNULL(Remarks, '') + CHAR(13) + @Log
                                 WHERE Id = @Id";

                await connection.ExecuteAsync(sqlUpdatePlan, new
                {
                    Rem = newRemaining,
                    Stat = newStatus,
                    Log = logEntry,
                    Id = model.Id
                }, transaction);

                transaction.Commit();
                return Json(new { success = true, message = "Planning berhasil disimpan!" });
            }
            catch (Exception ex)
            {
                transaction.Rollback();
                _logger.LogError(ex, "Gagal simpan planning untuk Id {Id}", model.Id);
                return Json(new { success = false, message = "Terjadi kesalahan internal: " + ex.Message });
            }
        }

        [HttpGet]
        public async Task<JsonResult> GetUnplannedData()
        {
            using var connection = new SqlConnection(_connectionString);
            var latestId = await connection.QueryFirstOrDefaultAsync<int>("SELECT TOP 1 Id FROM UploadHistory ORDER BY UploadDate DESC");

            var data = await connection.QueryAsync<PlanningDataViewModel>(
                "SELECT Id, ProdOrderNo, ItemNo FROM ProductionPlan WHERE UploadHistoryId = @LatestId ORDER BY ProdOrderNo, ItemNo",
                new { LatestId = latestId });

            return Json(new { combinedList = data.Select(d => new { id = d.Id, text = $"{d.ProdOrderNo} - {d.ItemNo}" }) });
        }

        [HttpGet]
        public async Task<JsonResult> GetAllSMTLines()
        {
            using var connection = new SqlConnection(_connectionString);
            var allLines = await connection.QueryAsync<string>(
                "SELECT DISTINCT SMTLine FROM ItemMaster WHERE SMTLine IS NOT NULL AND SMTLine != '' ORDER BY SMTLine");
            return Json(allLines);
        }

        [HttpGet]
        public async Task<IActionResult> EditSchedule(int id)
        {
            using var connection = new SqlConnection(_connectionString);

            string sql = @"SELECT ps.*, pp.Quantity as TotalPlanQty, pp.RemainingQuantity
                   FROM PlanningSchedule ps
                   INNER JOIN ProductionPlan pp ON ps.ProductionPlanId = pp.Id
                   WHERE ps.Id = @Id";

            var schedule = await connection.QueryFirstOrDefaultAsync<dynamic>(sql, new { Id = id });

            if (schedule == null) return NotFound();

            var uphConfig = await GetItemUPHConfiguration((string)schedule.ItemNo, connection);

            var viewModel = new PlanningDetailsViewModel
            {
                ScheduleIdToEdit = schedule.Id,
                Id = schedule.ProductionPlanId,
                ProdOrderNo = schedule.ProdOrderNo,
                ItemNo = schedule.ItemNo,
                PlannedQuantity = schedule.Quantity,
                RemainingQuantity = schedule.RemainingQuantity + schedule.Quantity,
                SuggestedLine = schedule.LineUsed,
                SuggestedStartDate = schedule.StartDate,
                StartTime = schedule.StartTime,
                KittingDaysMinimal = schedule.KittingDaysMinimal,
                UphConfig = uphConfig,
                AllSMTLines = await GetAllSMTLinesInDb(connection)
            };

            return PartialView("_PlanningDetailsPartial", viewModel);
        }
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> EditSchedule(PlanningDetailsViewModel model)
        {
            if (!model.ScheduleIdToEdit.HasValue)
                return Json(new { success = false, message = "ID Jadwal tidak valid." });

            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();
            using var transaction = connection.BeginTransaction();

            try
            {

                var oldSchedule = await connection.QueryFirstOrDefaultAsync<PlanningSchedule>(
                    "SELECT * FROM PlanningSchedule WHERE Id = @Id",
                    new { Id = model.ScheduleIdToEdit }, transaction);

                if (oldSchedule == null) return Json(new { success = false, message = "Jadwal tidak ditemukan." });

                var plan = await connection.QueryFirstOrDefaultAsync<ProductionPlan>(
                    "SELECT RemainingQuantity, Quantity FROM ProductionPlan WHERE Id = @Id",
                    new { Id = oldSchedule.ProductionPlanId }, transaction);

                decimal diff = model.PlannedQuantity - oldSchedule.Quantity;
                if ((plan.RemainingQuantity - diff) < -0.01m)
                {
                    return Json(new { success = false, message = $"Gagal! Total Qty melebihi balance master." });
                }
                var uphConfig = await GetItemUPHConfiguration(model.ItemNo, connection, transaction);
                decimal totalHours = (uphConfig.UphCombined > 0) ? (model.PlannedQuantity / (decimal)uphConfig.UphCombined) : 0;
                DateTime exactStart = model.SuggestedStartDate.Date.Add(TimeSpan.Parse(model.StartTime));
                DateTime exactEnd = CalculateFinishDateWithWorkHours(exactStart, totalHours, model.ShiftLimit);

                int totalDays = (exactEnd.Date - exactStart.Date).Days + 1;

                string sqlUpdateSchedule = @"
            UPDATE PlanningSchedule SET
                Quantity = @Quantity,
                LineUsed = @LineUsed,
                StartDate = @StartDate,
                FinishDate = @FinishDate,
                TotalHours = @TotalHours,
                TotalDays = @TotalDays,
                KittingDaysMinimal = @KittingDaysMinimal,
                KittingScheduleDate = @KittingScheduleDate,
                StartTime = @StartTime,
                StartShift = @StartShift,
                Remarks = @Remarks
            WHERE Id = @Id";

                await connection.ExecuteAsync(sqlUpdateSchedule, new
                {
                    Id = model.ScheduleIdToEdit.Value,
                    Quantity = model.PlannedQuantity,
                    LineUsed = model.SuggestedLine,
                    StartDate = model.SuggestedStartDate,
                    FinishDate = exactEnd.Date,
                    TotalHours = totalHours,
                    TotalDays = totalDays,
                    KittingDaysMinimal = model.KittingDaysMinimal,
                    KittingScheduleDate = model.SuggestedStartDate.AddDays(-model.KittingDaysMinimal),
                    StartTime = model.StartTime,
                    StartShift = (model.ShiftLimit == 8 ? 1 : (model.ShiftLimit == 16 ? 2 : 3)),
                    Remarks = model.Remarks
                }, transaction);

                decimal newRemaining = plan.RemainingQuantity - diff;
                string logEntry = $"[{DateTime.Now:HH:mm}] Edited: Date {model.SuggestedStartDate:dd/MM}, Time {model.StartTime}, ShiftLimit {model.ShiftLimit}h, Qty {model.PlannedQuantity}";

                await connection.ExecuteAsync(@"
            UPDATE ProductionPlan SET
                RemainingQuantity = @Rem,
                Remarks = ISNULL(Remarks, '') + CHAR(13) + @Log
            WHERE Id = @Id",
                    new { Rem = newRemaining, Log = logEntry, Id = oldSchedule.ProductionPlanId }, transaction);

                transaction.Commit();
                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                transaction.Rollback();
                _logger.LogError(ex, "Error edit schedule");
                return Json(new { success = false, message = ex.Message });
            }
        }

        private async Task UpdateProductionPlanAfterModification(SqlConnection connection, int planId, decimal newRemainingQuantity, string newStatus, string remarks, decimal plannedQuantity, string planningType)
        {
            string remarksLog = $"Plan {planningType}: QTY {plannedQuantity}, Sisa: {newRemainingQuantity}. ({remarks})";
            string sqlUpdatePlan = @"
                 UPDATE ProductionPlan
                 SET Status = @Status,
                     RemainingQuantity = @RemainingQuantity,
                     Remarks = ISNULL(Remarks, '') + CHAR(13) + CHAR(10) + @RemarksLog
                 WHERE Id = @Id";

            await connection.ExecuteAsync(sqlUpdatePlan, new
            {
                Id = planId,
                Status = newStatus,
                RemainingQuantity = newRemainingQuantity,
                RemarksLog = $"[{DateTime.Now:yyyy-MM-dd}] " + remarksLog
            });
        }

        [HttpGet]
        public async Task<IActionResult> GetPlanningDetails(int id)
        {
            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            var plan = await connection.QueryFirstOrDefaultAsync<ProductionPlan>(
                "SELECT * FROM ProductionPlan WHERE Id = @Id", new { Id = id });

            if (plan == null) return Json(new { error = true, message = "Data tidak ditemukan." });
            if (plan.RemainingQuantity <= 0) return Ok(new { error = true, message = $"PO {plan.ProdOrderNo} Selesai." });

            var uphConfig = await GetItemUPHConfiguration(plan.ItemNo, connection);
            string suggestedLine = uphConfig.DedicatedLines.FirstOrDefault() ?? "L1";

            var lastSchedule = await connection.QueryFirstOrDefaultAsync<PlanningSchedule>(
                @"SELECT TOP 1 StartDate, StartTime, TotalHours
                  FROM PlanningSchedule
                  WHERE LineUsed = @Line
                  ORDER BY StartDate DESC, StartTime DESC", new { Line = suggestedLine });

            DateTime suggestedStartDate = DateTime.Today.AddDays(1);
            string suggestedStartTime = "07:00";

            if (lastSchedule != null)
            {
                DateTime lastStart = lastSchedule.StartDate.Date.Add(TimeSpan.Parse(lastSchedule.StartTime));
                DateTime lastEnd = lastStart.AddHours((double)lastSchedule.TotalHours);
                suggestedStartDate = lastEnd.Date;
                suggestedStartTime = lastEnd.ToString("HH:mm");
            }

            var viewModel = new PlanningDetailsViewModel
            {
                Id = plan.Id,
                ProdOrderNo = plan.ProdOrderNo,
                ItemNo = plan.ItemNo,
                RemainingQuantity = plan.RemainingQuantity,
                PlannedQuantity = plan.RemainingQuantity,
                UphConfig = uphConfig,
                SuggestedLine = suggestedLine,
                AllSMTLines = await GetAllSMTLinesInDb(connection),
                SuggestedStartDate = suggestedStartDate,
                StartTime = suggestedStartTime,
                KittingDaysMinimal = 3
            };

            return PartialView("_PlanningDetailsPartial", viewModel);
        }
        [HttpGet]
        public async Task<IActionResult> GetLastTimeByLine(string line)
        {
            using var connection = new SqlConnection(_connectionString);
            var last = await connection.QueryFirstOrDefaultAsync<PlanningSchedule>(
                @"SELECT TOP 1 StartDate, StartTime, TotalHours
          FROM PlanningSchedule WHERE LineUsed = @Line
          ORDER BY StartDate DESC, StartTime DESC", new { Line = line });

            if (last == null)
            {
                return Json(new { success = true, nextDate = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd"), nextTime = "07:00" });
            }
            DateTime lastEnd = last.StartDate.Date.Add(TimeSpan.Parse(last.StartTime)).AddMinutes((double)(last.TotalHours * 60));
            return Json(new
            {
                success = true,
                nextDate = lastEnd.ToString("yyyy-MM-dd"),
                nextTime = lastEnd.ToString("HH:mm")
            });
        }

        private async Task<IEnumerable<PlanningSchedule>> GetWeeklySchedules(string itemNo, DateTime suggestedStartDate, SqlConnection connection)
        {
            var weeklySchedules = await connection.QueryAsync<PlanningSchedule>(
                    @"SELECT Id, StartDate, FinishDate, ProdOrderNo, ItemNo, Quantity, LineUsed, StartTime, TotalHours
                      FROM PlanningSchedule
                      WHERE ItemNo = @ItemNo AND StartDate >= @StartDate AND StartDate <= @EndDate
                      ORDER BY StartDate",
                    new { ItemNo = itemNo, StartDate = suggestedStartDate, EndDate = suggestedStartDate.AddDays(7) });
            return weeklySchedules;
        }

        private async Task<List<string>> GetAllSMTLinesInDb(SqlConnection connection)
        {
            return (await connection.QueryAsync<string>(
                "SELECT DISTINCT SMTLine FROM ItemMaster WHERE SMTLine IS NOT NULL AND SMTLine != '' ORDER BY SMTLine")).ToList();
        }

        [HttpPost]
        [Authorize]
        public async Task<IActionResult> DeleteSchedule(int id)
        {
            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();
            using var transaction = connection.BeginTransaction();
            try
            {

                var schedule = await connection.QueryFirstOrDefaultAsync<PlanningSchedule>(
                    "SELECT * FROM PlanningSchedule WHERE Id = @Id", new { Id = id }, transaction);

                if (schedule == null) return Json(new { success = false, message = "Jadwal tidak ditemukan." });

                await connection.ExecuteAsync("DELETE FROM PlanningSchedule WHERE Id = @Id", new { Id = id }, transaction);

                string sqlUpdatePlan = @"
            UPDATE ProductionPlan
            SET RemainingQuantity = RemainingQuantity + @Qty,
                Status = 'Planned (Partial)',
                Remarks = ISNULL(Remarks, '') + CHAR(13) + @Log
            WHERE Id = @PId";

                await connection.ExecuteAsync(sqlUpdatePlan, new
                {
                    Qty = schedule.Quantity,
                    PId = schedule.ProductionPlanId,
                    Log = $"[{DateTime.Now:HH:mm}] Deleted Schedule ID {id}, Qty {schedule.Quantity} returned to balance."
                }, transaction);

                transaction.Commit();
                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                transaction.Rollback();
                _logger.LogError(ex, "Gagal menghapus jadwal ID {Id}", id);
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpGet]
        [Authorize]
        public async Task<IActionResult> GetShortageAlerts()
        {
            using var connection = new SqlConnection(_connectionString);
            var tomorrow = DateTime.Today.AddDays(1);
            string sql = @"SELECT Id, ProdOrderNo, ItemNo, Quantity, KittingScheduleDate FROM PlanningSchedule WHERE CAST(KittingScheduleDate AS DATE) = CAST(@Tomorrow AS DATE)";
            var schedules = await connection.QueryAsync<PlanningSchedule>(sql, new { Tomorrow = tomorrow });
            var alerts = new List<ShortageAlertViewModel>();

            foreach (var s in schedules)
            {
                var reqs = await _inventoryService.CheckKittingStatus(s.ItemNo, s.Quantity);
                var shorts = reqs.Where(r => r.ShortageQty > 0).ToList();
                if (shorts.Any()) alerts.Add(new ShortageAlertViewModel
                {
                    ScheduleId = s.Id,
                    ProdOrderNo = s.ProdOrderNo,
                    ItemNo = s.ItemNo,
                    PlannedQuantity = s.Quantity,
                    KittingScheduleDate = s.KittingScheduleDate,
                    ShortageDetails = shorts
                });
            }
            return Json(alerts);
        }
        private async Task<int> GetTotalOutputAccumulative(string po, DateTime start, DateTime end, string customer, string itemNo)
        {
            using var connection = new SqlConnection(_connectionString);
            string sql = @"
                DECLARE @SideCount INT;
                SELECT @SideCount = COUNT(DISTINCT SIDE) FROM MESData WHERE WORKORDER = @PO AND PROJECTNO = @ProjectNo;

                SELECT
                    ISNULL(
                        CASE
                            WHEN @SideCount > 1 THEN SUM(AGSOUTPUT) / 2
                            ELSE SUM(AGSOUTPUT)
                        END, 0)
                FROM MESData
                WHERE WORKORDER = @PO
                  AND PROJECTNO = @ProjectNo
                  AND TRY_CAST(RUNDATE AS DATE) BETWEEN @Start AND @End";

            return await connection.ExecuteScalarAsync<int>(sql, new
            {
                PO = po,
                ProjectNo = itemNo,
                Start = start.Date,
                End = end.Date
            });
        }
        private async Task SyncDatabaseWithMESData(IEnumerable<SMTLineScheduleViewModel> schedules)
        {
            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            var uniqueOrders = schedules
                .GroupBy(x => new { x.ProdOrderNo, x.ItemNo })
                .Select(g => g.First())
                .ToList();

            foreach (var item in uniqueOrders)
            {
                string sqlTotalAccumulative = @"
                    DECLARE @SideCount INT;
                    SELECT @SideCount = COUNT(DISTINCT SIDE) FROM MESData WHERE WORKORDER = @PO AND PROJECTNO = @ProjectNo;

                    SELECT
                        ISNULL(
                            CASE
                                WHEN @SideCount > 1 THEN SUM(AGSOUTPUT) / 2
                                ELSE SUM(AGSOUTPUT)
                            END, 0)
                    FROM MESData
                    WHERE WORKORDER = @PO AND PROJECTNO = @ProjectNo";

                int grandTotalOutput = await connection.ExecuteScalarAsync<int>(sqlTotalAccumulative, new
                {
                    PO = item.ProdOrderNo,
                    ProjectNo = item.ItemNo
                });

                string sqlUpdatePlan = @"
                    UPDATE ProductionPlan
                    SET
                        FinishedQuantity = @TotalOutput,
                        RemainingQuantity = CASE
                            WHEN (Quantity - @TotalOutput) < 0 THEN 0
                            ELSE (Quantity - @TotalOutput)
                        END
                    WHERE ProdOrderNo = @PO AND ItemNo = @Item";

                await connection.ExecuteAsync(sqlUpdatePlan, new
                {
                    TotalOutput = grandTotalOutput,
                    PO = item.ProdOrderNo,
                    Item = item.ItemNo
                });

                string sqlMESDetails = @"
                    SELECT TOP 1 SIDE, UPH
                    FROM MESData
                    WHERE WORKORDER = @PO AND PROJECTNO = @ProjectNo
                    ORDER BY RUNDATE DESC, START DESC";

                var latestMES = await connection.QueryFirstOrDefaultAsync<dynamic>(sqlMESDetails, new { PO = item.ProdOrderNo, ProjectNo = item.ItemNo });

                if (latestMES != null)
                {
                    string side = latestMES.SIDE ?? "TOP";
                    int mesUph = latestMES.UPH ?? 0;

                    var existing = await connection.QueryFirstOrDefaultAsync<int?>(
                        "SELECT Id FROM ItemMaster WHERE ItemNo = @ItemNo AND SMTSide = @Side",
                        new { ItemNo = item.ItemNo, Side = side });

                    if (existing == null && mesUph > 0)
                    {
                        await connection.ExecuteAsync(@"
                            INSERT INTO ItemMaster (ItemNo, SMTSide, SMTLine, UPH)
                            VALUES (@ItemNo, @Side, @Line, @UPH)",
                            new { ItemNo = item.ItemNo, Side = side, Line = item.LineUsed, UPH = mesUph });

                        _logger.LogInformation("Auto-Registered ItemMaster for PO {PO}", item.ProdOrderNo);
                    }
                }
            }
        }
        private DateTime CalculateFinishDateWithWorkHours(DateTime startDateTime, decimal totalHours, int shiftLimit = 3)
        {
            DateTime current = startDateTime;
            double remainingHours = (double)totalHours;
            double maxHoursPerDay = shiftLimit * 8.0;

            while (remainingHours > 0)
            {

                if (current.DayOfWeek == DayOfWeek.Sunday)
                {
                    current = current.Date.AddDays(1).AddHours(7);
                    continue;
                }
                DateTime workStartToday = current.Date.AddHours(7);
                double hoursAlreadyWorkedToday = (current - workStartToday).TotalHours;
                if (hoursAlreadyWorkedToday < 0) hoursAlreadyWorkedToday = 0;

                double availableToday = maxHoursPerDay - hoursAlreadyWorkedToday;
                DateTime limitToday = current.AddHours(availableToday);
                DateTime physicalLimit = (current.DayOfWeek == DayOfWeek.Saturday)
                                         ? current.Date.AddHours(23)
                                         : current.Date.AddDays(1).AddHours(7);
                DateTime endOfSlot = (limitToday < physicalLimit) ? limitToday : physicalLimit;
                double actualAvailableNow = (endOfSlot - current).TotalHours;

                if (actualAvailableNow <= 0)
                {
                    current = (current.DayOfWeek == DayOfWeek.Saturday)
                              ? current.Date.AddDays(2).AddHours(7)
                              : current.Date.AddDays(1).AddHours(7);
                    continue;
                }

                if (remainingHours <= actualAvailableNow)
                {
                    current = current.AddHours(remainingHours);
                    remainingHours = 0;
                }
                else
                {
                    remainingHours -= actualAvailableNow;
                    current = endOfSlot;
                }
            }
            return current;
        }
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> SaveManualUph(string itemNo, int topUph, int botUph, string line)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                await connection.OpenAsync();
                if (topUph > 0)
                {
                    await connection.ExecuteAsync(@"
                IF EXISTS (SELECT 1 FROM ItemMaster WHERE ItemNo = @ItemNo AND SMTSide = 'TOP')
                BEGIN
                    UPDATE ItemMaster SET UPH = @UPH, SMTLine = @Line WHERE ItemNo = @ItemNo AND SMTSide = 'TOP'
                END
                ELSE
                BEGIN
                    INSERT INTO ItemMaster (ItemNo, SMTSide, SMTLine, UPH) VALUES (@ItemNo, 'TOP', @Line, @UPH)
                END", new { ItemNo = itemNo, Line = line, UPH = topUph });
                }
                if (botUph > 0)
                {
                    await connection.ExecuteAsync(@"
                IF EXISTS (SELECT 1 FROM ItemMaster WHERE ItemNo = @ItemNo AND (SMTSide = 'BOTTOM' OR SMTSide = 'BOT'))
                BEGIN
                    UPDATE ItemMaster SET UPH = @UPH, SMTLine = @Line WHERE ItemNo = @ItemNo AND (SMTSide = 'BOTTOM' OR SMTSide = 'BOT')
                END
                ELSE
                BEGIN
                    INSERT INTO ItemMaster (ItemNo, SMTSide, SMTLine, UPH) VALUES (@ItemNo, 'BOTTOM', @Line, @UPH)
                END", new { ItemNo = itemNo, Line = line, UPH = botUph });
                }

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }
    }
}

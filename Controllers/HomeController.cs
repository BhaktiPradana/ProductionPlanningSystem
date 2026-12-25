using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using ProductionPlanningSystem.Models;
using ProductionPlanningSystem.Models.ViewModels;
using System.Data;
using System.Diagnostics;

namespace ProductionPlanningSystem.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly string _connectionString;

        public HomeController(IConfiguration configuration, ILogger<HomeController> logger)
        {
            _logger = logger;
            _connectionString = configuration.GetConnectionString("DefaultConnection") ??
                                throw new ArgumentNullException("DefaultConnection");
        }

        public async Task<IActionResult> Index()
        {
            using var connection = new SqlConnection(_connectionString);
            var allLines = await connection.QueryAsync<string>(
                "SELECT DISTINCT SMTLine FROM ItemMaster WHERE SMTLine IS NOT NULL AND SMTLine != '' ORDER BY SMTLine");

            var viewModel = new LiveMonitoringViewModel
            {
                AvailableSMTLines = allLines.ToList()
            };
            return View(viewModel);
        }

        [HttpGet]
        public async Task<IActionResult> GetLiveDataByRWO()
        {
            DateTime todayDate = DateTime.Today;
            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            string sqlActiveToday = @"
        SELECT DISTINCT WORKORDER, PROJECTNO, LINE, CUSTOMER, MAX(START) as MaxStart
        FROM MESData
        WHERE (CAST(START AS DATE) = CAST(@Today AS DATE))
           OR (CAST(START AS DATE) <= CAST(@Today AS DATE) AND CAST([END] AS DATE) >= CAST(@Today AS DATE))
        GROUP BY WORKORDER, PROJECTNO, LINE, CUSTOMER
        ORDER BY MaxStart DESC";

            var activeOrdersRaw = (await connection.QueryAsync<dynamic>(sqlActiveToday, new { Today = todayDate })).ToList();
            var finalResult = new List<LiveMonitoringData>();

            for (int i = 1; i <= 6; i++)
            {
                string currentLineLabel = $"Line {i}";
                var ordersInLine = activeOrdersRaw.Where(x => {
                    string lineDb = x.LINE?.ToString() ?? "";
                    return lineDb == i.ToString() || lineDb == $"Line {i}" || lineDb == $"L{i}";
                }).ToList();

                if (!ordersInLine.Any())
                {
                    finalResult.Add(new LiveMonitoringData { SMTLine = currentLineLabel, ProdOrderNo = "-", ItemNo = "-", Remarks = "No Production Schedule", HourlyDetails = new List<HourlyData>() });
                    continue;
                }

                foreach (var order in ordersInLine)
                {
                    var latestGlobalInfo = await connection.QueryFirstOrDefaultAsync<dynamic>(@"
                SELECT TOP 1 LINE, MAX(START) as LastTime
                FROM MESData WHERE WORKORDER = @PO AND AGSOUTPUT > 0
                GROUP BY LINE ORDER BY LastTime DESC", new { PO = order.WORKORDER });

                    string actualActiveLine = latestGlobalInfo?.LINE?.ToString() ?? order.LINE.ToString();
                    bool isCurrentLineLegacy = (actualActiveLine != order.LINE.ToString());
                    var statsLine = await connection.QueryFirstOrDefaultAsync<dynamic>(@"
                SELECT
                    SUM(CASE WHEN SIDE = 'TOP' THEN AGSOUTPUT ELSE 0 END) as TopSum,
                    SUM(CASE WHEN SIDE IN ('BOT', 'BOTTOM') THEN AGSOUTPUT ELSE 0 END) as BotSum
                FROM MESData WHERE WORKORDER = @PO AND LINE = @Line",
                        new { PO = order.WORKORDER, Line = order.LINE });
                    int totalGlobalOutput = await connection.ExecuteScalarAsync<int>(
                        "SELECT SUM(AGSOUTPUT) FROM MESData WHERE WORKORDER = @PO", new { PO = order.WORKORDER });
                    DateTime now = DateTime.Now;
                    bool isTopRunning = await connection.ExecuteScalarAsync<bool>(@"
                SELECT CASE WHEN EXISTS (
                    SELECT 1 FROM MESData WHERE WORKORDER = @PO AND LINE = @Line AND SIDE = 'TOP'
                    AND START >= DATEADD(HOUR, -2, @Now) AND AGSOUTPUT > 0
                ) THEN 1 ELSE 0 END", new { PO = order.WORKORDER, Line = order.LINE, Now = now });

                    bool isBotRunning = await connection.ExecuteScalarAsync<bool>(@"
                SELECT CASE WHEN EXISTS (
                    SELECT 1 FROM MESData WHERE WORKORDER = @PO AND LINE = @Line AND SIDE IN ('BOT','BOTTOM')
                    AND START >= DATEADD(HOUR, -2, @Now) AND AGSOUTPUT > 0
                ) THEN 1 ELSE 0 END", new { PO = order.WORKORDER, Line = order.LINE, Now = now });
                    var planInfo = await connection.QueryFirstOrDefaultAsync<dynamic>(@"
                    SELECT
                        pp.Description,
                        pp.Remarks,
                        ps.Quantity as TargetQty
                    FROM ProductionPlan pp
                    LEFT JOIN PlanningSchedule ps ON pp.Id = ps.ProductionPlanId
                    WHERE pp.ProdOrderNo = @PO AND pp.ItemNo = @Item",
                                        new { PO = order.WORKORDER, Item = order.PROJECTNO });
                    int mesLotSize = await connection.ExecuteScalarAsync<int>(@"
                    SELECT TOP 1 LOTSIZE FROM MESData
                    WHERE WORKORDER = @PO AND PROJECTNO = @Item",
                    new { PO = order.WORKORDER, Item = order.PROJECTNO });
                    decimal finalPlannedQty = 0;
                    if (order.WORKORDER == "-" || planInfo?.TargetQty == null)
                    {
                        finalPlannedQty = (decimal)mesLotSize;
                    }
                    else
                    {
                        finalPlannedQty = (decimal)planInfo.TargetQty;
                    }

                    string alertMessage = isCurrentLineLegacy
                    ? $"<span class='text-danger fw-bold'>MOVING LINE:</span> Pindah ke Line {actualActiveLine}"
                    : null;

                    var card = new LiveMonitoringData
                    {
                        SMTLine = currentLineLabel,
                        ProdOrderNo = order.WORKORDER,
                        ItemNo = order.PROJECTNO,
                        Customer = order.CUSTOMER,
                        Description = planInfo?.Description ?? "-",
                        PlannedQuantity = finalPlannedQty,
                        TotalOutput = totalGlobalOutput,
                        TopOutput = (int)(statsLine?.TopSum ?? 0),
                        BotOutput = (int)(statsLine?.BotSum ?? 0),
                        SideType = ((int)(statsLine?.TopSum ?? 0) > 0 && (int)(statsLine?.BotSum ?? 0) > 0) ? "Double-Side" : "Single-Side",
                        TopStatus = isTopRunning ? "On Progress" : "Inactive",
                        BotStatus = isBotRunning ? "On Progress" : "Inactive",
                        PreviousLineAlert = alertMessage,
                        EstimatedFinishTime = isCurrentLineLegacy ? "MOVED" : "Running"
                    };
                    string sqlHourly = @"
                    SELECT START, [END], SIDE, UPH, AGSOUTPUT
                    FROM MESData
                    WHERE WORKORDER = @PO
                      AND LINE = @Line
                      AND CAST(START AS DATE) <= CAST(@Today AS DATE)
                    ORDER BY CAST(START AS DATE) DESC, START ASC";

                    var hourlyRows = await connection.QueryAsync<dynamic>(sqlHourly, new
                    {
                        PO = order.WORKORDER,
                        Line = order.LINE,
                        Today = todayDate
                    });

                    var filteredHourlyDetails = new List<HourlyData>();
                    decimal runningTotalAccumulator = 0;
                    string lastDateTracker = "";
                    bool hasShownZeroForToday = false;

                    foreach (var hr in hourlyRows)
                    {
                        var row = (IDictionary<string, object>)hr;
                        DateTime startTime = (DateTime)row["START"];
                        DateTime endTime = (DateTime)row["END"];
                        int currentOutput = (int)(row["AGSOUTPUT"] ?? 0);
                        string currentSide = row["SIDE"]?.ToString() ?? "-";
                        int currentUph = (int)(row["UPH"] ?? 0);

                        string currentDateStr = startTime.ToString("yyyy-MM-dd");
                        if (currentDateStr != lastDateTracker)
                        {
                            lastDateTracker = currentDateStr;
                            hasShownZeroForToday = false;
                        }

                        if (currentOutput == 0)
                        {
                            if (hasShownZeroForToday) continue;
                            hasShownZeroForToday = true;
                        }
                        else
                        {
                            hasShownZeroForToday = false;
                        }
                        if (runningTotalAccumulator >= finalPlannedQty && finalPlannedQty > 0)
                        {
                            break;
                        }

                        runningTotalAccumulator += currentOutput;

                        filteredHourlyDetails.Add(new HourlyData
                        {
                            Hours = startTime.ToString("dd-MMM") + " | " +
                                    startTime.ToString("HH:mm") + " - " +
                                    endTime.ToString("HH:mm"),
                            Side = currentSide,
                            UPH = currentUph,
                            Output = currentOutput
                        });
                    }

                    card.TotalOutput = runningTotalAccumulator;
                    card.HourlyDetails = filteredHourlyDetails;

                    finalResult.Add(card);
                }
            }
            return Ok(finalResult);
        }
        private async Task UpdateProductionPlanDatabase(string po, string item, decimal totalOutput, decimal plannedQty)
        {
            try
            {
                using var conn = new SqlConnection(_connectionString);
                string sql = @"UPDATE ProductionPlan SET
                       FinishedQuantity = @Total,
                       RemainingQuantity = CASE WHEN (@Plan - @Total) < 0 THEN 0 ELSE (@Plan - @Total) END
                       WHERE ProdOrderNo = @PO AND ItemNo = @Item";
                await conn.ExecuteAsync(sql, new { Total = totalOutput, Plan = plannedQty, PO = po, Item = item });
            }
            catch {  }
        }
        [HttpGet]
        public async Task<IActionResult> GetWeeklySchedule(string line, string? startDate, string? endDate)
        {
            try
            {
                DateTime start = string.IsNullOrEmpty(startDate) ? DateTime.Today : DateTime.Parse(startDate);
                DateTime end = string.IsNullOrEmpty(endDate) ? DateTime.Today.AddDays(7) : DateTime.Parse(endDate);

                string dbLine = line.Contains("Line 1") ? "L1" :
                                line.Contains("Line 2") ? "L2" :
                                line.Contains("Line 3") ? "L3" :
                                line.Contains("Line 4") ? "L4" :
                                line.Contains("Line 5") ? "L5" :
                                line.Contains("Line 6") ? "L6" : line;

                using var connection = new SqlConnection(_connectionString);

                string sql = @"
            SELECT ps.Id AS ScheduleId, ps.ProdOrderNo, ps.ItemNo, pp.Description,
                   pp.CustomerNo AS Customer, ps.Quantity AS PlannedQuantity,
                   ps.StartDate, ps.FinishDate, ps.TotalHours, ps.StartTime, ps.Remarks
            FROM PlanningSchedule ps
            INNER JOIN ProductionPlan pp ON ps.ProductionPlanId = pp.Id
            WHERE ps.LineUsed = @Line AND (ps.StartDate <= @End AND ps.FinishDate >= @Start)
            ORDER BY ps.StartDate ASC, ps.StartTime ASC";

                var rawSchedules = await connection.QueryAsync<ScheduleCardViewModel>(sql, new { Line = dbLine, Start = start, End = end });

                var expandedSchedules = new List<ScheduleCardViewModel>();

                foreach (var item in rawSchedules)
                {

                    string sqlSum = "SELECT ISNULL(SUM(AGSOUTPUT), 0) FROM MESData WHERE WORKORDER = @PO AND PROJECTNO = @Item";
                    int totalActual = await connection.ExecuteScalarAsync<int>(sqlSum, new { PO = item.ProdOrderNo, Item = item.ItemNo });

                    item.RemainingQuantity = item.PlannedQuantity - totalActual;
                    if (item.RemainingQuantity < 0) item.RemainingQuantity = 0;
                    item.KittingStatus = (item.RemainingQuantity <= 0) ? "Completed" : "Full Kit";

                    DateTime current = item.StartDate.Date;
                    while (current <= item.FinishDate.Date)
                    {
                        if (current >= start.Date && current <= end.Date)
                        {
                            expandedSchedules.Add(new ScheduleCardViewModel
                            {
                                ScheduleId = item.ScheduleId,
                                ProdOrderNo = item.ProdOrderNo,
                                ItemNo = item.ItemNo,
                                Description = item.Description,
                                Customer = item.Customer,
                                PlannedQuantity = item.PlannedQuantity,
                                RemainingQuantity = item.RemainingQuantity,
                                StartDate = item.StartDate,
                                FinishDate = item.FinishDate,
                                StartTime = item.StartTime,
                                TotalHours = (int)Math.Ceiling((decimal)item.TotalHours),
                                Remarks = item.Remarks,
                                KittingStatus = item.KittingStatus,
                                CurrentViewDate = current
                            });
                        }
                        current = current.AddDays(1);
                    }
                }

                return Ok(expandedSchedules.OrderBy(x => x.CurrentViewDate).ThenBy(x => x.StartTime));
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ex.Message });
            }
        }
        private async Task<List<HourlyDisplayData>> GetHourlyDataFromDb(string rwo, DateTime runDate, string line)
        {
            var results = new List<HourlyDisplayData>();
            using var connection = new SqlConnection(_connectionString);

            string sql = @"
            SELECT
                LINE AS SMTLine,
                WORKORDER AS WorkOrder,
                CUSTOMER AS Customer,
                PROJECTNO AS ProjectNo,
                UPH,
                AGSOUTPUT AS Output,
                SIDE AS Side,
                FORMAT(START, 'HH:mm') + ' - ' + FORMAT([END], 'HH:mm') AS Hours
            FROM [dbo].[MESData]
            WHERE WORKORDER = @RWO
              AND CAST(RUNDATE AS DATE) = CAST(@RunDate AS DATE)
              AND LINE = @Line
            ORDER BY START ASC";

            var dbData = await connection.QueryAsync<dynamic>(sql, new
            {
                RWO = rwo,
                RunDate = runDate,
                Line = line
            });

            foreach (var item in dbData)
            {
                results.Add(new HourlyDisplayData
                {
                    SMTLine = item.SMTLine,
                    WorkOrder = item.WorkOrder,
                    Customer = item.Customer,
                    ProjectNo = item.ProjectNo,
                    Hours = item.Hours,
                    UPH = item.UPH ?? 0,
                    Output = item.Output ?? 0,
                    Side = item.Side ?? "-"
                });
            }
            return results;
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
        private async Task<List<HourlyDisplayData>> FetchAndProcessHourlyDataFromDb(string rwo, string tanggal)
        {
            using var connection = new SqlConnection(_connectionString);
            string sql = @"SELECT AGSOUTPUT as Output FROM MESData WHERE WORKORDER = @RWO AND RUNDATE = @Date";
            var data = await connection.QueryAsync<HourlyDisplayData>(sql, new { RWO = rwo, Date = tanggal });
            return data.ToList();
        }

        private async Task UpdateProductionPlanProgress(IEnumerable<LiveMonitoringData> liveData)
        {
            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();
            using var transaction = connection.BeginTransaction();
            try
            {
                foreach (var data in liveData)
                {
                    var sql = @"UPDATE ProductionPlan SET FinishedQuantity = @TotalOutput,
                                RemainingQuantity = CASE WHEN (Quantity - @TotalOutput) < 0 THEN 0 ELSE (Quantity - @TotalOutput) END
                                WHERE ProdOrderNo = @PO AND ItemNo = @Item";
                    await connection.ExecuteAsync(sql, new { TotalOutput = data.TotalOutput, PO = data.ProdOrderNo, Item = data.ItemNo }, transaction: transaction);
                }
                transaction.Commit();
            }
            catch (Exception ex)
            {
                transaction.Rollback();
                _logger.LogError(ex, "Error saat sinkronisasi ProductionPlan");
            }
        }
    }
}

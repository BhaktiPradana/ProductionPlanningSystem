using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using ProductionPlanningSystem.Models.ViewModels;

namespace ProductionPlanningSystem.Controllers
{
    public class IctFctController : Controller
    {
        private readonly string _connectionString;
        public IctFctController(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("ICTFCTConnection");
        }
        public IActionResult Index()
        {
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> GetDailyTracking()
        {
            using var connection = new SqlConnection(_connectionString);
            string opLogic = "CASE WHEN OPERATION = 'Post EOL Test' THEN 'FCT' WHEN OPERATION = 'ICT Test' THEN 'ICT' ELSE OPERATION END";
            string sqlHourly = $@"
            SELECT
                {opLogic} as OpGroup,
                RWO,
                DATEPART(HOUR, TIMEPOSTED) as ProductionHour,
                COUNT(DISTINCT SERIALNUMBER) as TotalOutput
            FROM ICTFCT
            WHERE CAST(TIMEPOSTED AS DATE) = CAST(GETDATE() AS DATE)
            AND (OPERATION = 'ICT Test' OR OPERATION = 'Post EOL Test')
            AND (STATUS = -1 OR STATUS = 10)
            GROUP BY {opLogic}, RWO, DATEPART(HOUR, TIMEPOSTED)
            ORDER BY OpGroup, ProductionHour";
                    string sqlSummary = $@"
            WITH BaseData AS (
                SELECT
                    FORMAT(TIMEPOSTED, 'yyyy-MM-dd') as [Date],
                    RWO,
                    {opLogic} as Operation,
                    SERIALNUMBER,
                    STATUS,
                    ROW_NUMBER() OVER (PARTITION BY SERIALNUMBER, RWO, {opLogic} ORDER BY TIMEPOSTED ASC) as GlobalTestOrderAsc,
                    ROW_NUMBER() OVER (PARTITION BY SERIALNUMBER, RWO, {opLogic} ORDER BY TIMEPOSTED DESC) as GlobalTestOrderDesc
                FROM ICTFCT
                WHERE OPERATION IN ('ICT Test', 'Post EOL Test')
            ),
            SerialMetrics AS (
                SELECT
                    [Date], RWO, Operation, SERIALNUMBER,
                    MAX(CASE WHEN GlobalTestOrderAsc = 1 AND STATUS = -1 THEN 1 ELSE 0 END) as isFPYPass,
                    MAX(CASE WHEN STATUS = -1 THEN 1 ELSE 0 END) as isFinalPass,
                    CASE WHEN MAX(CASE WHEN GlobalTestOrderDesc = 1 AND STATUS = 10 THEN 1 ELSE 0 END) = 1
                              AND MAX(CASE WHEN STATUS = -1 THEN 1 ELSE 0 END) = 0
                         THEN 1 ELSE 0 END as isTrueFail
                FROM BaseData
                GROUP BY [Date], RWO, Operation, SERIALNUMBER
            )
            SELECT
                [Date], RWO, Operation,
                SUM(isFPYPass) as Pass,
                SUM(isTrueFail) as Fail,
                SUM(isFinalPass) as FinalPass
            FROM SerialMetrics
            GROUP BY [Date], RWO, Operation
            ORDER BY CAST([Date] AS DATE) DESC, RWO ASC";
                    string sqlAnnual = $@"
            WITH MonthlyRwoMetrics AS (
                SELECT
                    {opLogic} as Operation,
                    RWO,
                    MONTH(TIMEPOSTED) as ProductionMonth,
                    CAST(COUNT(DISTINCT CASE WHEN STATUS = -1 THEN SERIALNUMBER END) AS FLOAT) /
                    NULLIF(COUNT(DISTINCT SERIALNUMBER), 0) * 100 as RwoYield
                FROM ICTFCT
                WHERE TIMEPOSTED >= DATEADD(YEAR, -1, GETDATE())
                AND OPERATION IN ('ICT Test', 'Post EOL Test')
                GROUP BY {opLogic}, RWO, MONTH(TIMEPOSTED)
            )
            SELECT
                ProductionMonth as [Month],
                DATENAME(MONTH, DATEADD(MONTH, ProductionMonth, -1)) as MonthName,
                AVG(CASE WHEN Operation = 'ICT' THEN RwoYield ELSE NULL END) as IctAvgYield,
                AVG(CASE WHEN Operation = 'FCT' THEN RwoYield ELSE NULL END) as FctAvgYield
            FROM MonthlyRwoMetrics
            GROUP BY ProductionMonth
            ORDER BY ProductionMonth ASC";

            try
            {
                var hourlyRaw = await connection.QueryAsync<dynamic>(sqlHourly);
                var summaryRaw = await connection.QueryAsync<RwoSummary>(sqlSummary);
                var annualRaw = await connection.QueryAsync<AnnualYieldSummary>(sqlAnnual);

                var viewModel = new IctFctSummaryViewModel
                {
                    HourlyReports = hourlyRaw.GroupBy(x => (string)x.OpGroup)
                        .Select(g => new IctFctHourlyReport
                        {
                            Operation = g.Key,
                            Data = g.Select(d => new HourlyProduction
                            {
                                Rwo = d.RWO,
                                Hour = d.ProductionHour,
                                HourRange = $"{d.ProductionHour:D2}:00 - {(d.ProductionHour + 1):D2}:00",
                                Count = d.TotalOutput
                            }).ToList()
                        }).ToList(),
                    RwoSummaries = summaryRaw.ToList(),
                    AnnualSummaries = annualRaw.ToList()
                };

                return Json(viewModel);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Internal Server Error: {ex.Message}");
            }
        }
        [HttpGet]
        public async Task<IActionResult> GetRwoDetail(string rwo, string operation, string date)
        {
            using var connection = new SqlConnection(_connectionString);
            string sql = @"
            WITH RankedData AS (
                SELECT
                    t.SERIALNUMBER, t.TIMEPOSTED, t.STATUS,
                    pm.ModelName, pm.Description,
                    ROW_NUMBER() OVER (PARTITION BY t.SERIALNUMBER ORDER BY t.TIMEPOSTED ASC) as TestOrder
                FROM ICTFCT t
                LEFT JOIN ProjectModels pm ON
                    REPLACE(t.SERIALNUMBER, '-', '') LIKE '%' + REPLACE(pm.ModelName, '-', '') + '%'
                WHERE t.RWO = @RWO
                  AND (CASE WHEN t.OPERATION = 'Post EOL Test' THEN 'FCT' WHEN t.OPERATION = 'ICT Test' THEN 'ICT' ELSE t.OPERATION END) = @Op
            )
            SELECT
                SERIALNUMBER,
                ModelName,
                Description,
                FORMAT(MAX(TIMEPOSTED), 'yyyy-MM-dd HH:mm:ss') as TimePosted,
                MAX(CASE WHEN TestOrder = 1 THEN CASE WHEN STATUS = -1 THEN 'PASS' WHEN STATUS = 10 THEN 'FAIL' ELSE 'OTHER' END END) as FirstTest,
                MAX(CASE WHEN TestOrder = 2 THEN CASE WHEN STATUS = -1 THEN 'PASS' WHEN STATUS = 10 THEN 'FAIL' ELSE 'OTHER' END END) as SecondTest,
                MAX(CASE WHEN TestOrder = 3 THEN CASE WHEN STATUS = -1 THEN 'PASS' WHEN STATUS = 10 THEN 'FAIL' ELSE 'OTHER' END END) as ThirdTest
            FROM RankedData
            WHERE SERIALNUMBER IN (SELECT SERIALNUMBER FROM ICTFCT WHERE RWO = @RWO AND CAST(TIMEPOSTED AS DATE) = CAST(@Date AS DATE))
            GROUP BY SERIALNUMBER, ModelName, Description
            ORDER BY TimePosted DESC";

            var details = await connection.QueryAsync<RwoDetailViewModel>(sql, new { RWO = rwo, Op = operation, Date = date });
            return Json(details);
        }
        [HttpGet]
        public async Task<IActionResult> GetFailureDetails(string rwo, string operation, string date)
        {
            using var connection = new SqlConnection(_connectionString);
            string sql = @"
    WITH GlobalSerialHistory AS (
        SELECT
            SERIALNUMBER, OPERATOR, TIMEPOSTED, STATUS, RWO,
            MAX(CASE WHEN STATUS = -1 THEN 1 ELSE 0 END) OVER (PARTITION BY SERIALNUMBER, RWO) as EverPassed,
            ROW_NUMBER() OVER (PARTITION BY SERIALNUMBER, RWO ORDER BY TIMEPOSTED DESC) as LatestOrder
        FROM ICTFCT
        WHERE RWO = @RWO
          AND (CASE
                WHEN OPERATION = 'Post EOL Test' THEN 'FCT'
                WHEN OPERATION = 'ICT Test' THEN 'ICT'
                ELSE OPERATION END) = @Op
    )
    SELECT
        ls.SERIALNUMBER,
        ls.OPERATOR,
        FORMAT(ls.TIMEPOSTED, 'yyyy-MM-dd HH:mm:ss') as TimePosted,
        rem.RemarkText as Remarks
    FROM GlobalSerialHistory ls
    LEFT JOIN FailureRemarks rem ON ls.SERIALNUMBER = rem.SerialNumber
                                AND ls.RWO = rem.RWO
                                AND rem.Operation = @Op
    WHERE ls.LatestOrder = 1
      AND ls.STATUS = 10
      AND ls.EverPassed = 0
      AND CAST(ls.TIMEPOSTED AS DATE) = CAST(@Date AS DATE)
    ORDER BY ls.TIMEPOSTED DESC";

            try
            {
                var failures = await connection.QueryAsync<FailureDetailViewModel>(sql, new
                {
                    RWO = rwo,
                    Op = operation,
                    Date = date
                });

                return Json(failures);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Database Error: {ex.Message}");
            }
        }
        [HttpPost]
        public async Task<IActionResult> SaveFailureRemark([FromBody] FailureRemarkEntry entry)
        {
            using var connection = new SqlConnection(_connectionString);
            string sql = @"
                IF EXISTS (SELECT 1 FROM FailureRemarks WHERE SerialNumber = @SerialNumber AND RWO = @RWO AND Operation = @Operation)
                BEGIN
                    UPDATE FailureRemarks
                    SET RemarkText = @RemarkText, UpdatedAt = GETDATE(), OperatorName = @OperatorName
                    WHERE SerialNumber = @SerialNumber AND RWO = @RWO AND Operation = @Operation
                END
                ELSE
                BEGIN
                    INSERT INTO FailureRemarks (SerialNumber, RWO, Operation, RemarkText, OperatorName)
                    VALUES (@SerialNumber, @RWO, @Operation, @RemarkText, @OperatorName)
                END";

            await connection.ExecuteAsync(sql, entry);
            return Ok(new { message = "Remark saved successfully" });
        }
        [HttpGet]
        public async Task<IActionResult> GetExportData(string operation, string date)
        {
            using var connection = new SqlConnection(_connectionString);
            string opLogic = "CASE WHEN OPERATION = 'Post EOL Test' THEN 'FCT' WHEN OPERATION = 'ICT Test' THEN 'ICT' ELSE OPERATION END";

            string sql = $@"
            WITH RawData AS (
                SELECT
                    SERIALNUMBER,
                    RWO,
                    TIMEPOSTED,
                    STATUS,
                    {opLogic} as OpGroup,
                    DATEPART(HOUR, TIMEPOSTED) as ProductionHour,
                    ROW_NUMBER() OVER (PARTITION BY SERIALNUMBER, {opLogic} ORDER BY TIMEPOSTED ASC) as TestOrder,
                    MAX(CASE WHEN STATUS = -1 THEN 1 ELSE 0 END) OVER (PARTITION BY SERIALNUMBER, {opLogic}) as EverPassed
                FROM ICTFCT
                WHERE CAST(TIMEPOSTED AS DATE) = CAST(@Date AS DATE)
                  AND (OPERATION = 'ICT Test' OR OPERATION = 'Post EOL Test')
            ),
            HourlyStats AS (
                SELECT
                    RWO,
                    ProductionHour,
                    COUNT(DISTINCT SERIALNUMBER) as TotalOutput,
                    COUNT(DISTINCT CASE WHEN TestOrder = 1 THEN SERIALNUMBER END) as FirstTest,
                    COUNT(DISTINCT CASE WHEN TestOrder = 2 THEN SERIALNUMBER END) as SecondTest,
                    COUNT(DISTINCT CASE WHEN TestOrder = 3 THEN SERIALNUMBER END) as ThirdTest,
                    COUNT(DISTINCT CASE WHEN STATUS = 10 AND EverPassed = 0 THEN SERIALNUMBER END) as FailCount
                FROM RawData
                WHERE OpGroup = @Op
                GROUP BY RWO, ProductionHour
            )
            SELECT
                h.*,
                (SELECT STRING_AGG(CAST(RemarkText AS NVARCHAR(MAX)), ' | ')
                 FROM FailureRemarks
                 WHERE Operation = @Op
                   AND RWO = h.RWO
                   AND CAST(UpdatedAt AS DATE) = CAST(@Date AS DATE)) as HourlyRemarks
            FROM HourlyStats h
            ORDER BY RWO ASC, ProductionHour ASC";

            var data = await connection.QueryAsync<dynamic>(sql, new { Op = operation, Date = date });
            return Json(data);
        }
        [HttpPost]
        public async Task<IActionResult> SaveProjectModel([FromBody] ProjectInfo model)
        {
            if (string.IsNullOrEmpty(model.ModelName)) return BadRequest("Model Name is required.");

            using var connection = new SqlConnection(_connectionString);
            string sql = @"
        IF NOT EXISTS (SELECT 1 FROM ProjectModels WHERE ModelName = @ModelName)
        BEGIN
            INSERT INTO ProjectModels (ModelName, Description)
            VALUES (@ModelName, @Description)
        END
        ELSE
        BEGIN
            UPDATE ProjectModels SET Description = @Description WHERE ModelName = @ModelName
        END";

            await connection.ExecuteAsync(sql, model);
            return Ok(new { message = "Project Model saved successfully" });
        }
    }
}

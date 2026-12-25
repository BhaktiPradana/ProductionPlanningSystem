namespace ProductionPlanningSystem.Models.ViewModels
{
    public class IctFctHourlyReport
    {
        public string Operation { get; set; }
        public List<HourlyProduction> Data { get; set; } = new();
    }

    public class HourlyProduction
    {
        public int Hour { get; set; }
        public string HourRange { get; set; }
        public int Count { get; set; }
        public string Rwo { get; set; }
    }
    public class IctFctSummaryViewModel
    {
        public List<IctFctHourlyReport> HourlyReports { get; set; } = new();
        public List<RwoSummary> RwoSummaries { get; set; } = new();
        public List<AnnualYieldSummary> AnnualSummaries { get; set; } = new();
    }

    public class RwoSummary
    {
        public string Date { get; set; }
        public string Rwo { get; set; }
        public string Operation { get; set; }
        public int Pass { get; set; }
        public int Fail { get; set; }
        public int Total => Pass + Fail;
        public int FinalPass { get; set; }
    }
    public class RwoDetailViewModel
    {
        public string SerialNumber { get; set; }
        public string TimePosted { get; set; }
        public string FirstTest { get; set; }
        public string SecondTest { get; set; }
        public string ThirdTest { get; set; }
        public string ModelName { get; set; }
        public string Description { get; set; }
    }
    public class FailureDetailViewModel
    {
        public string SerialNumber { get; set; }
        public string Operator { get; set; }
        public string TimePosted { get; set; }
        public string Remarks { get; set; }
    }
    public class FailureRemarkEntry
    {
        public string SerialNumber { get; set; }
        public string RWO { get; set; }
        public string Operation { get; set; }
        public string RemarkText { get; set; }
        public string OperatorName { get; set; }
    }
    public class AnnualYieldSummary
    {
        public int Month { get; set; }
        public string MonthName { get; set; }
        public double IctAvgYield { get; set; }
        public double FctAvgYield { get; set; }
    }
    public class ProjectInfo
    {
        public string ModelName { get; set; }
        public string Description { get; set; }
    }
}

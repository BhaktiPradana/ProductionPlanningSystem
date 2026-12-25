using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace ProductionPlanningSystem.Models.ViewModels
{
    public class HourlyData
    {
        public string? Hours { get; set; }
        public int UPH { get; set; }
        public int Output { get; set; }
        public string? Side { get; set; }
        public string? StartTime { get; set; }
        public string? EndTime { get; set; }
        public string? Remarks { get; set; }
    }
    public class HourlyDisplayData
    {
        public string SMTLine { get; set; } = "N/A";
        public string WorkOrder { get; set; } = string.Empty;
        public string Customer { get; set; } = string.Empty;
        public string ProjectNo { get; set; } = string.Empty;

        public string Hours { get; set; } = "-";
        public int UPH { get; set; } = 0;
        public int Output { get; set; } = 0;
        public string Side { get; set; } = "-";
    }

    public class TargetApiData
    {
        public string? workorder { get; set; }
        public string? projectno { get; set; }
        public int uph { get; set; }
        public int output { get; set; }
        public string? side { get; set; }
        public string? start { get; set; }
        public string? end { get; set; }
        public string? hours { get; set; }
        public bool isdeleted { get; set; }

        public string? line { get; set; }
        public string? customer { get; set; }
    }

    public class LiveMonitoringData
    {
        public string SMTLine { get; set; } = "N/A";
        public string ProdOrderNo { get; set; } = string.Empty;
        public string ItemNo { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Customer { get; set; } = string.Empty;
        public decimal PlannedQuantity { get; set; } = 0;
        public decimal Balance { get; set; } = 0;
        public decimal TotalOutput { get; set; } = 0;
        public int LastUPH { get; set; } = 0;
        public string LastSide { get; set; } = "-";
        public string LastUpdateHour { get; set; } = "-";
        public string EstimatedFinishTime { get; set; } = "-";
        public string TimeRemainingText { get; set; } = "-";
        public string Remarks { get; set; }
        public string SideType { get; set; } = "Single-Side";
        public int TopOutput { get; set; }
        public int BotOutput { get; set; }
        public string FirstRunSide { get; set; } = "TOP";
        public string TopStatus { get; set; } = "Closed";
        public string BotStatus { get; set; } = "Closed";
        public string? PreviousLineAlert { get; set; }
        public List<HourlyData> HourlyDetails { get; set; } = new List<HourlyData>();
    }

    public class LiveMonitoringViewModel
    {
        public List<string> AvailableSMTLines { get; set; } = new List<string>();
        public List<LiveMonitoringData> CombinedData { get; set; } = new List<LiveMonitoringData>();
    }

    public class UphMaster
    {
        public string ItemNo { get; set; } = string.Empty;
        public int UphTop { get; set; }
        public int UphBottom { get; set; }
        public string SMTLine { get; set; } = string.Empty;
    }
    public class ScheduleCardViewModel
    {
        public int ScheduleId { get; set; }
        public string ProdOrderNo { get; set; } = string.Empty;
        public string ItemNo { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Customer { get; set; } = string.Empty;
        public decimal PlannedQuantity { get; set; }
        public decimal RemainingQuantity { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime FinishDate { get; set; }
        public DateTime CurrentViewDate { get; set; }
        public string StartTime { get; set; } = string.Empty;
        public string LineUsed { get; set; } = string.Empty;
        public string KittingStatus { get; set; } = "N/A";
        public string Remarks { get; set; } = string.Empty;
        public int TotalHours { get; set; }
    }
}

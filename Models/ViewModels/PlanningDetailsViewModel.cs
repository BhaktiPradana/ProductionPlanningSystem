using System.ComponentModel.DataAnnotations;

namespace ProductionPlanningSystem.Models.ViewModels
{
    public class PlanningDetailsViewModel : ProductionPlan
    {
        public ItemUPHConfiguration? UphConfig { get; set; }
        public decimal CalculatedTotalHours { get; set; }
        public List<PlanningSchedule> ExistingSchedules { get; set; } = new List<PlanningSchedule>();

        public string SuggestedLine { get; set; } = string.Empty;

        public List<string> AllDedicatedLines { get; set; } = new List<string>();
        public List<string> AllSMTLines { get; set; } = new List<string>();
        public DateTime SuggestedStartDate { get; set; }
        public int KittingDaysMinimal { get; set; }
        public DateTime KittingScheduleDate { get; set; }

        public string PlanningType { get; set; } = "Full";
        public decimal PlannedQuantity { get; set; }
        public List<PartialPlanningDetail> PartialDetails { get; set; } = new List<PartialPlanningDetail>();
        public string StartTime { get; set; } = "07:00";
        public int? ScheduleIdToEdit { get; set; } = null;
        public decimal? ManualUph { get; set; }
        public decimal? ManualUphTop { get; set; }
        public decimal? ManualUphBottom { get; set; }
        [Display(Name = "Daily Shift Limit")]
        public int ShiftLimit { get; set; } = 3;
    }
    public class PartialPlanningDetail
    {
        public DateTime Date { get; set; }
        public decimal Quantity { get; set; }
        public string? StartTime { get; set; }
        public int ShiftLimit { get; set; }
    }
}

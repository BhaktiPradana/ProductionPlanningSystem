namespace ProductionPlanningSystem.Models
{
    public class PlanningSchedule
    {
        public int Id { get; set; }
        public int ProductionPlanId { get; set; }
        public string ProdOrderNo { get; set; } = string.Empty;
        public string ItemNo { get; set; } = string.Empty;
        public decimal Quantity { get; set; }
        public string LineUsed { get; set; } = string.Empty;
        public DateTime StartDate { get; set; }
        public DateTime FinishDate { get; set; }
        public decimal TotalHours { get; set; }
        public int TotalDays { get; set; }
        public int StartShift { get; set; }
        public string StartTime { get; set; } = "07:00";
        public int KittingDaysMinimal { get; set; }
        public DateTime KittingScheduleDate { get; set; }
        public string? Remarks { get; set; }
    }
}

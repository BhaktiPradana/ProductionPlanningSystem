namespace ProductionPlanningSystem.Models
{
    public class ProjectComponentRequirement
    {
        public string ComponentName { get; set; } = string.Empty;
        public string MPN { get; set; } = string.Empty;
        public int RequiredQtyPerUnit { get; set; }
        public decimal TotalRequiredQty { get; set; }
        public int AvailableStock { get; set; }
        public decimal ShortageQty { get; set; }
    }
}

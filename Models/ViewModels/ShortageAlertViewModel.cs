namespace ProductionPlanningSystem.Models.ViewModels
{
    public class ShortageAlertViewModel
    {
        public int ScheduleId { get; set; }
        public string ProdOrderNo { get; set; } = string.Empty;
        public string ItemNo { get; set; } = string.Empty;
        public decimal PlannedQuantity { get; set; }
        public DateTime KittingScheduleDate { get; set; }
        public List<ProjectComponentRequirement> ShortageDetails { get; set; } = new List<ProjectComponentRequirement>();

        public string ShortageJson
        {
            get
            {
                return System.Text.Json.JsonSerializer.Serialize(ShortageDetails);
            }
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using ProductionPlanningSystem.Models;

namespace ProductionPlanningSystem.Models.ViewModels
{

    public class KittingScheduleViewModel
    {
        public int Id { get; set; }
        public string ProdOrderNo { get; set; } = string.Empty;
        public string ItemNo { get; set; } = string.Empty;
        public decimal Quantity { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime KittingScheduleDate { get; set; }
        public string? Remarks { get; set; }
        public int ProductionPlanId { get; set; }
    }

    public class KittingScheduleItem : KittingScheduleViewModel
    {

        public List<ProjectComponentRequirement> Shortages { get; set; } = new List<ProjectComponentRequirement>();

        public string ActualKittingStatus { get; set; } = "Checking...";

        public string ShortageJson
        {
            get
            {
                return JsonSerializer.Serialize(Shortages.Where(s => s.ShortageQty > 0).ToList());
            }
        }
    }
}

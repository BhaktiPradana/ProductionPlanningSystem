using ProductionPlanningSystem.Models;
using System.Collections.Generic;

namespace ProductionPlanningSystem.Models.ViewModels
{
    public class ProductionIndexViewModel
    {
        public IEnumerable<ProductionPlan> ProductionPlans { get; set; } = new List<ProductionPlan>();
        public string StatusFilter { get; set; } = string.Empty;
        public DateTime FilterStartDate { get; set; }
        public DateTime FilterEndDate { get; set; }
        public Dictionary<string, List<SMTLineScheduleViewModel>> SmtLineSchedules { get; set; } = new Dictionary<string, List<SMTLineScheduleViewModel>>();
        public bool ShowCapacityAlert { get; set; }
        public List<string> AlertMessages { get; set; } = new List<string>();
    }

    public class SMTLineScheduleViewModel
    {
        public int Id { get; set; }
        public string LineUsed { get; set; } = string.Empty;
        public string ProdOrderNo { get; set; } = string.Empty;
        public string ItemNo { get; set; } = string.Empty;
        public decimal Quantity { get; set; }
        public decimal FinishedQuantity { get; set; }
        public decimal RemainingQuantity { get; set; }
        public DateTime DatePlan { get; set; }
        public DateTime ActualStartDate { get; set; }
        public DateTime FinishDate { get; set; }
        public decimal TotalHours { get; set; }
        public string StartTime { get; set; } = string.Empty;
        public string CustomerNo { get; set; } = string.Empty;
        public string KittingStatus { get; set; } = string.Empty;
        public int ComponentCount { get; set; }
        public DateTime KittingDate { get; set; }
        public string Remarks { get; set; } = string.Empty;
        public string SideType { get; set; } = "1-Side";
        public int TopOutput { get; set; }
        public int BotOutput { get; set; }
        public bool IsDoubleSide => TopOutput > 0 && BotOutput > 0;
    }
}

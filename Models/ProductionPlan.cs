using System.ComponentModel.DataAnnotations;

namespace ProductionPlanningSystem.Models
{
    public class ProductionPlan
    {

        public int Id { get; set; }

        public string Planner { get; set; } = string.Empty;
        public string Status { get; set; } = "New";
        public DateTime? StartingDate { get; set; }
        public DateTime? ReleasedDate { get; set; }

        [Display(Name = "Prod. Order No.")]
        public string ProdOrderNo { get; set; } = string.Empty;

        [Display(Name = "Item No.")]
        public string ItemNo { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        [Display(Name = "Customer No.")]
        public string CustomerNo { get; set; } = string.Empty;

        [Display(Name = "Part Revision")]
        public string PartRevision { get; set; } = string.Empty;

        [Display(Name = "Component Count")]
        public int? ComponentCount { get; set; }

        [DisplayFormat(DataFormatString = "{0:NO}")]
        public decimal Quantity { get; set; }

        [Display(Name = "Finished Quantity")]
        [DisplayFormat(DataFormatString = "{0:NO}")]
        public decimal FinishedQuantity { get; set; }

        [Display(Name = "Remaining Quantity")]
        [DisplayFormat(DataFormatString = "{0:NO}")]
        public decimal RemainingQuantity { get; set; }

        [Display(Name = "Due Date")]
        public DateTime? DueDate { get; set; }

        [Display(Name = "No of Days")]
        public int NoOfDays { get; set; }

        [Display(Name = "Unit Cost")]
        public decimal UnitCost { get; set; }

        [Display(Name = "Cost Amount")]
        public decimal CostAmount { get; set; }

        [Display(Name = "Unit Price")]
        public decimal UnitPrice { get; set; }

        [Display(Name = "% Kitting Material")]
        public decimal? KittingMaterialPercentage { get; set; }
        public string Remarks { get; set; } = string.Empty;
        public int? UploadHistoryId { get; set; }
        public UploadHistory? UploadHistory { get; set; }
    }
}

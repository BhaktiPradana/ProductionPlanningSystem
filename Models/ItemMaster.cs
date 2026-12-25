using System.ComponentModel.DataAnnotations;

namespace ProductionPlanningSystem.Models
{
    public class ItemMaster
    {
        public int Id { get; set; }

        [Display(Name = "Item No.")]
        public string ItemNo { get; set; } = string.Empty;

        [Display(Name = "SMT Side")]
        public string SMTSide { get; set; } = string.Empty;

        [Display(Name = "SMT Line")]
        public string SMTLine { get; set; } = string.Empty;

        public int UPH { get; set; }
    }
    public class ItemUPHConfiguration
    {
        public string ItemNo { get; set; } = string.Empty;
        public int UphTop { get; set; }
        public int UphBottom { get; set; }
        public int UphCombined { get; set; }
        public List<string> DedicatedLines { get; set; } = new List<string>();
    }
}

using System.ComponentModel.DataAnnotations;

namespace ProductionPlanningSystem.Models
{
    public class UploadHistory
    {
        public int Id { get; set; }

        [Display(Name = "File Name")]
        public string FileName { get; set; } = string.Empty;

        [Display(Name = "Upload Date")]
        public DateTime UploadDate { get; set; } = DateTime.Now;

        [Display(Name = "Uploaded By")]
        public string UploadedBy { get; set; } = "System";

        [Display(Name = "Total Records")]
        public int TotalRecords { get; set; }

        public string Status { get; set; } = "Success";
    }
}

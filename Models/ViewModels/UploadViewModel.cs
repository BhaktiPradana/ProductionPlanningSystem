using System.ComponentModel.DataAnnotations;

namespace ProductionPlanningSystem.Models.ViewModels
{
    public class UploadViewModel
    {
        [Required(ErrorMessage = "Pilih file Excel untuk diunggah.")]
        [Display(Name = "File Excel Produksi")]
        public IFormFile? ExcelFile { get; set; }
    }
}

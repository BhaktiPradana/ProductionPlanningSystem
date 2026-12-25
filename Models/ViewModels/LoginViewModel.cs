using System.ComponentModel.DataAnnotations;

namespace ProductionPlanningSystem.Models.ViewModels
{
    public class LoginViewModel
    {
        [Required]
        [Display(Name = "Employee Badge Number")]
        public string EmployeeBadgeNumber { get; set; } = string.Empty;

        [Required]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;
    }
}

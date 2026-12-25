using System.ComponentModel.DataAnnotations;

namespace ProductionPlanningSystem.Models
{
    public class User
    {

        [Required]
        [Display(Name = "Employee Badge Number")]
        public string EmployeeBadgeNumber { get; set; } = string.Empty;

        [Required]
        [Display(Name = "Full Name")]
        public string FullName { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        public string PasswordHash { get; set; } = string.Empty;
        public string? Salt { get; set; } = string.Empty;
    }
}

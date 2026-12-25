using System.ComponentModel.DataAnnotations;

namespace ProductionPlanningSystem.Models.ViewModels
{
    public class RegisterViewModel : User
    {
        [Required]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required]
        [DataType(DataType.Password)]
        [Compare("Password", ErrorMessage = "Password dan Konfirmasi Password tidak cocok.")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}

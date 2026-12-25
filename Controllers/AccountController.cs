using Microsoft.AspNetCore.Mvc;
using ProductionPlanningSystem.Models;
using ProductionPlanningSystem.Services;
using Dapper;
using Microsoft.AspNetCore.Authentication;
using System.Security.Claims;
using Microsoft.Data.SqlClient;
using ProductionPlanningSystem.Models.ViewModels;
using Microsoft.Extensions.Logging;

namespace ProductionPlanningSystem.Controllers
{
    public class AccountController : Controller
    {
        private readonly string _connectionString;
        private readonly ILogger<AccountController> _logger;

        public AccountController(IConfiguration configuration, ILogger<AccountController> logger)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection") ??
                                throw new ArgumentNullException("DefaultConnection");
            _logger = logger;
        }

        [HttpGet]
        public IActionResult Register()
        {
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            _logger.LogInformation("Percobaan Registrasi untuk Badge: {BadgeNumber}", model.EmployeeBadgeNumber);

            if (!ModelState.IsValid)
            {
                _logger.LogWarning("Registrasi Gagal: Model State Invalid.");
                return View(model);
            }

            try
            {

                var (hash, salt) = PasswordHasher.HashPassword(model.Password);
                _logger.LogDebug("Password hash berhasil dibuat.");

                using var connection = new SqlConnection(_connectionString);

                var existingUser = await connection.QueryFirstOrDefaultAsync<User>(
                    "SELECT EmployeeBadgeNumber FROM Users WHERE EmployeeBadgeNumber = @BadgeNumber",
                    new { BadgeNumber = model.EmployeeBadgeNumber });

                if (existingUser != null)
                {
                    ModelState.AddModelError(nameof(model.EmployeeBadgeNumber), "Badge Number sudah terdaftar.");
                    _logger.LogWarning("Registrasi Gagal: Badge Number {BadgeNumber} sudah ada.", model.EmployeeBadgeNumber);
                    return View(model);
                }

                var sql = @"INSERT INTO Users (EmployeeBadgeNumber, FullName, Email, PasswordHash, Salt) VALUES (@EmployeeBadgeNumber, @FullName, @Email, @PasswordHash, @Salt)";

                await connection.ExecuteAsync(sql, new { model.EmployeeBadgeNumber, model.FullName, model.Email, PasswordHash = hash, Salt = salt });

                _logger.LogInformation("Registrasi Berhasil untuk Badge: {BadgeNumber}", model.EmployeeBadgeNumber);
                TempData["SuccessMessage"] = "Registrasi berhasil! Silakan Login.";
                return RedirectToAction("Login");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saat Registrasi Badge {BadgeNumber}.", model.EmployeeBadgeNumber);
                ModelState.AddModelError("", "Terjadi error saat registrasi. Coba lagi.");
                return View(model);
            }
        }

        [HttpGet]
        public IActionResult Login(string returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
        {
            _logger.LogInformation("Percobaan Login untuk Badge: {BadgeNumber}", model.EmployeeBadgeNumber);
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            User? user = null;
            try
            {
                using (var connection = new SqlConnection(_connectionString))
                {
                    user = await connection.QueryFirstOrDefaultAsync<User>(
                        "SELECT * FROM Users WHERE EmployeeBadgeNumber = @BadgeNumber", new { BadgeNumber = model.EmployeeBadgeNumber });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error Koneksi DB saat Login untuk Badge: {BadgeNumber}", model.EmployeeBadgeNumber);
                ModelState.AddModelError("", "Error koneksi database.");
                return View(model);
            }

            if (user == null || !PasswordHasher.VerifyPassword(model.Password, user.PasswordHash))
            {
                ModelState.AddModelError("", "Badge Number atau Password salah.");
                _logger.LogWarning("Login Gagal: Kredensial tidak valid untuk Badge: {BadgeNumber}", model.EmployeeBadgeNumber);
                return View(model);
            }

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.EmployeeBadgeNumber),
                new Claim(ClaimTypes.Name, user.FullName),
                new Claim(ClaimTypes.Email, user.Email),
            };

            var claimsIdentity = new ClaimsIdentity(claims, "CookieAuth");

            await HttpContext.SignInAsync("CookieAuth", new ClaimsPrincipal(claimsIdentity));

            if (Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }
            _logger.LogInformation("Login Berhasil: {BadgeNumber}", model.EmployeeBadgeNumber);
            return RedirectToAction("Index", "Production");
        }

        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync("CookieAuth");
            return RedirectToAction("Login");
        }
    }
}

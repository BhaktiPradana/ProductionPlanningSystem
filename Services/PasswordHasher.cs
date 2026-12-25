using BCrypt.Net;

namespace ProductionPlanningSystem.Services
{
    public static class PasswordHasher
    {

        public static (string Hash, string Salt) HashPassword(string password)
        {

            string hash = BCrypt.Net.BCrypt.HashPassword(password, 12);

            return (hash, string.Empty);

        }

        public static bool VerifyPassword(string password, string storedHash)
        {
            return BCrypt.Net.BCrypt.Verify(password, storedHash);
        }
    }
}

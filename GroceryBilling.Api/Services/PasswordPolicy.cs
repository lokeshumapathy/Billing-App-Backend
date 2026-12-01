namespace GroceryBilling.Api.Services
{
    public static class PasswordPolicy
    {
        // The password the seeded "admin" account ships with (see AppDbContext).
        public const string DefaultAdminPassword = "admin123";
        public const int MinLength = 6;

        public static bool IsDefaultPassword(string password) => password == DefaultAdminPassword;

        /// <summary>Returns an error message for an unacceptable new password, or null if it is fine.</summary>
        public static string? Validate(string? password)
        {
            if (string.IsNullOrWhiteSpace(password) || password.Length < MinLength)
                return $"Password must be at least {MinLength} characters.";
            if (IsDefaultPassword(password))
                return "That is the factory-default password. Please choose a different one.";
            return null;
        }
    }
}

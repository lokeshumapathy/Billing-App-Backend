using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using GroceryBilling.Api.Models;
using Microsoft.IdentityModel.Tokens;

namespace GroceryBilling.Api.Services
{
    public static class TokenService
    {
        // Claim added to the token when the user must change their password before doing anything else.
        public const string MustChangePasswordClaim = "mustChangePassword";

        private const string KeyFileName = "jwt-signing.key";
        private const int MinKeyBytes = 32; // HMAC-SHA256 needs at least 256 bits

        private static SymmetricSecurityKey? _key;

        private static SymmetricSecurityKey Key =>
            _key ?? throw new InvalidOperationException("TokenService.Initialize must be called at startup.");

        /// <summary>
        /// Loads the token signing key. Order of preference:
        ///   1. Configuration "Jwt:SigningKey" (appsettings or the Jwt__SigningKey environment variable)
        ///   2. The jwt-signing.key file in the data folder
        ///   3. A new random key, written to jwt-signing.key so it survives restarts
        /// Each shop installation therefore gets its own secret key, and nothing secret lives in source code.
        /// </summary>
        public static void Initialize(IConfiguration config, string dataFolder)
        {
            var configured = config["Jwt:SigningKey"];
            if (!string.IsNullOrWhiteSpace(configured))
            {
                var bytes = Encoding.UTF8.GetBytes(configured);
                if (bytes.Length < MinKeyBytes)
                    throw new InvalidOperationException($"Jwt:SigningKey must be at least {MinKeyBytes} characters long.");
                _key = new SymmetricSecurityKey(bytes);
                return;
            }

            var keyPath = Path.Combine(dataFolder, KeyFileName);
            if (File.Exists(keyPath))
            {
                var existing = Convert.FromBase64String(File.ReadAllText(keyPath).Trim());
                if (existing.Length >= MinKeyBytes)
                {
                    _key = new SymmetricSecurityKey(existing);
                    return;
                }
            }

            var generated = RandomNumberGenerator.GetBytes(64);
            File.WriteAllText(keyPath, Convert.ToBase64String(generated));
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(keyPath, UnixFileMode.UserRead | UnixFileMode.UserWrite); // owner-only
            _key = new SymmetricSecurityKey(generated);
        }

        public static string GenerateToken(User user, bool mustChangePassword = false)
        {
            var claims = new List<Claim>
            {
                new("uid", user.Id.ToString()),
                new("name", user.Username),
                new("fullName", user.FullName),
                new("role", user.Role.ToString())
            };
            if (mustChangePassword)
                claims.Add(new Claim(MustChangePasswordClaim, "true"));

            var creds = new SigningCredentials(Key, SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                claims: claims,
                expires: DateTime.UtcNow.AddHours(14), // covers a full shop day
                signingCredentials: creds);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        public static TokenValidationParameters GetValidationParameters() => new()
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = Key,
            // Short claim names, matching exactly what GenerateToken writes (no framework remapping).
            RoleClaimType = "role",
            NameClaimType = "name"
        };
    }
}

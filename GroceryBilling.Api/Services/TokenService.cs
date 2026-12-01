using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using GroceryBilling.Api.Models;
using Microsoft.IdentityModel.Tokens;

namespace GroceryBilling.Api.Services
{
    public static class TokenService
    {
        // Fixed local signing key — fine for a single offline shop deployment.
        // (When this app goes online/multi-system later, move this to a real secret/config.)
        private const string SigningKey = "grocery-billing-offline-signing-key-change-if-online-2026";

        public static string GenerateToken(User user)
        {
            var claims = new[]
            {
                new Claim("uid", user.Id.ToString()),
                new Claim("name", user.Username),
                new Claim("fullName", user.FullName),
                new Claim("role", user.Role.ToString())
            };

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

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
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
            // Short claim names, matching exactly what GenerateToken writes (no framework remapping).
            RoleClaimType = "role",
            NameClaimType = "name"
        };
    }
}

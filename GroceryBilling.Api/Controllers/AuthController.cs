using GroceryBilling.Api.Data;
using GroceryBilling.Api.DTOs;
using GroceryBilling.Api.Models;
using GroceryBilling.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GroceryBilling.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly AppDbContext _db;
        public AuthController(AppDbContext db) => _db = db;

        [HttpPost("login")]
        [AllowAnonymous]
        public async Task<IActionResult> Login(LoginDto dto)
        {
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == dto.Username && u.IsActive);
            if (user == null || !PasswordHasher.Verify(dto.Password, user.PasswordHash, user.PasswordSalt))
                return Unauthorized("Invalid username or password.");

            return Ok(new
            {
                token = TokenService.GenerateToken(user),
                user.Id,
                user.Username,
                user.FullName,
                Role = user.Role.ToString()
            });
        }

        [HttpGet("users")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetUsers()
        {
            var users = await _db.Users
                .Where(u => u.IsActive)
                .OrderBy(u => u.Username)
                .Select(u => new { u.Id, u.Username, u.FullName, Role = u.Role.ToString(), u.CreatedAt })
                .ToListAsync();
            return Ok(users);
        }

        [HttpPost("users")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> CreateUser(CreateUserDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.Username) || string.IsNullOrWhiteSpace(dto.Password))
                return BadRequest("Username and password are required.");
            if (dto.Password.Length < 4)
                return BadRequest("Password must be at least 4 characters.");
            if (await _db.Users.AnyAsync(u => u.Username == dto.Username))
                return BadRequest("That username is already taken.");

            var (hash, salt) = PasswordHasher.Hash(dto.Password);
            var user = new User
            {
                Username = dto.Username.Trim(),
                FullName = dto.FullName.Trim(),
                Role = dto.Role,
                PasswordHash = hash,
                PasswordSalt = salt
            };
            _db.Users.Add(user);
            await _db.SaveChangesAsync();
            return Ok(new { user.Id, user.Username, user.FullName, Role = user.Role.ToString() });
        }

        // Admin resets any user's password (including their own)
        [HttpPut("users/{id}/password")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> ChangePassword(int id, ChangePasswordDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.NewPassword) || dto.NewPassword.Length < 4)
                return BadRequest("Password must be at least 4 characters.");
            var user = await _db.Users.FindAsync(id);
            if (user == null) return NotFound();

            var (hash, salt) = PasswordHasher.Hash(dto.NewPassword);
            user.PasswordHash = hash;
            user.PasswordSalt = salt;
            await _db.SaveChangesAsync();
            return NoContent();
        }

        [HttpDelete("users/{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeactivateUser(int id)
        {
            var user = await _db.Users.FindAsync(id);
            if (user == null) return NotFound();
            if (user.Role == UserRole.Admin &&
                await _db.Users.CountAsync(u => u.Role == UserRole.Admin && u.IsActive) <= 1)
                return BadRequest("Cannot deactivate the last remaining admin account.");

            user.IsActive = false;
            await _db.SaveChangesAsync();
            return NoContent();
        }
    }
}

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

            // Anyone still using the factory-default password must pick a new one before using the app.
            var mustChange = PasswordPolicy.IsDefaultPassword(dto.Password);
            return Ok(LoginResponse(user, mustChange));
        }

        // Any logged-in user changes their own password. This is the only endpoint a user
        // flagged with "must change password" is allowed to call (see Program.cs).
        [HttpPost("change-password")]
        public async Task<IActionResult> ChangeOwnPassword(ChangeOwnPasswordDto dto)
        {
            var uid = User.FindFirst("uid")?.Value;
            var user = uid == null ? null : await _db.Users.FindAsync(int.Parse(uid));
            if (user == null || !user.IsActive) return Unauthorized();

            if (!PasswordHasher.Verify(dto.CurrentPassword, user.PasswordHash, user.PasswordSalt))
                return BadRequest("Your current password is wrong.");
            if (dto.NewPassword == dto.CurrentPassword)
                return BadRequest("The new password must be different from the current one.");
            var problem = PasswordPolicy.Validate(dto.NewPassword);
            if (problem != null) return BadRequest(problem);

            var (hash, salt) = PasswordHasher.Hash(dto.NewPassword);
            user.PasswordHash = hash;
            user.PasswordSalt = salt;
            await _db.SaveChangesAsync();

            // Fresh token without the "must change password" flag
            return Ok(LoginResponse(user, mustChangePassword: false));
        }

        private static object LoginResponse(User user, bool mustChangePassword) => new
        {
            token = TokenService.GenerateToken(user, mustChangePassword),
            user.Id,
            user.Username,
            user.FullName,
            Role = user.Role.ToString(),
            MustChangePassword = mustChangePassword
        };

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
            var problem = PasswordPolicy.Validate(dto.Password);
            if (problem != null) return BadRequest(problem);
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
            var problem = PasswordPolicy.Validate(dto.NewPassword);
            if (problem != null) return BadRequest(problem);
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

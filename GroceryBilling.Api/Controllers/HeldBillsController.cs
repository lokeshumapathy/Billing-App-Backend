using System.Text.Json;
using GroceryBilling.Api.Data;
using GroceryBilling.Api.DTOs;
using GroceryBilling.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GroceryBilling.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class HeldBillsController : ControllerBase
    {
        private readonly AppDbContext _db;
        public HeldBillsController(AppDbContext db) => _db = db;

        // List all currently held bills, most recent first — for the "Held Bills" panel
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var held = await _db.HeldBills
                .Include(h => h.Customer)
                .OrderByDescending(h => h.CreatedAt)
                .ToListAsync();

            var result = held.Select(h => new
            {
                h.Id,
                h.CreatedAt,
                h.Note,
                h.PriceType,
                CustomerName = h.Customer?.Name ?? "Walk-in Customer",
                Items = JsonSerializer.Deserialize<List<HeldBillItemDto>>(h.ItemsJson) ?? new()
            });

            return Ok(result);
        }

        // Park the current cart — stock is NOT touched
        [HttpPost]
        public async Task<IActionResult> Create(CreateHeldBillDto dto)
        {
            if (dto.Items == null || dto.Items.Count == 0)
                return BadRequest("Cannot hold an empty cart.");

            var held = new HeldBill
            {
                CustomerId = dto.CustomerId,
                PriceType = dto.PriceType,
                ItemsJson = JsonSerializer.Serialize(dto.Items),
                Note = dto.Note,
                CreatedAt = DateTime.UtcNow
            };

            _db.HeldBills.Add(held);
            await _db.SaveChangesAsync();
            return Ok(new { held.Id, held.CreatedAt });
        }

        // Remove a held bill — called once it's resumed into the billing screen, or discarded
        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            var held = await _db.HeldBills.FindAsync(id);
            if (held == null) return NotFound();
            _db.HeldBills.Remove(held);
            await _db.SaveChangesAsync();
            return NoContent();
        }
    }
}

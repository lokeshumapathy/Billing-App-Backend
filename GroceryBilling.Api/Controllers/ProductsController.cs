using GroceryBilling.Api.Data;
using GroceryBilling.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GroceryBilling.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ProductsController : ControllerBase
    {
        private readonly AppDbContext _db;
        public ProductsController(AppDbContext db) => _db = db;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] string? search)
        {
            var query = _db.Products.Where(p => p.IsActive).AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(p => p.Name.ToLower().Contains(search.ToLower()));

            var products = await query.OrderBy(p => p.Name).ToListAsync();
            return Ok(products);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            var product = await _db.Products.FindAsync(id);
            if (product == null) return NotFound();
            return Ok(product);
        }

        [HttpPost]
        [Authorize(Roles = "Admin")] // staff can view and sell products, but not change prices or stock
        public async Task<IActionResult> Create(Product product)
        {
            if (string.IsNullOrWhiteSpace(product.Name))
                return BadRequest("Product name is required.");
            if (product.WholesalePrice < 0 || product.RetailPrice < 0)
                return BadRequest("Prices cannot be negative.");

            product.Name = product.Name.Trim();
            product.Id = 0;
            product.CreatedAt = DateTime.UtcNow;
            _db.Products.Add(product);
            await _db.SaveChangesAsync();
            return CreatedAtAction(nameof(GetById), new { id = product.Id }, product);
        }

        [HttpPut("{id}")]
        [Authorize(Roles = "Admin")] // staff can view and sell products, but not change prices or stock
        public async Task<IActionResult> Update(int id, Product updated)
        {
            var product = await _db.Products.FindAsync(id);
            if (product == null) return NotFound();

            if (string.IsNullOrWhiteSpace(updated.Name))
                return BadRequest("Product name is required.");
            if (updated.WholesalePrice < 0 || updated.RetailPrice < 0)
                return BadRequest("Prices cannot be negative.");

            product.Name = updated.Name.Trim();
            product.UnitType = updated.UnitType;
            product.UnitLabel = updated.UnitLabel;
            product.WholesalePrice = updated.WholesalePrice;
            product.RetailPrice = updated.RetailPrice;
            product.StockQty = updated.StockQty;

            await _db.SaveChangesAsync();
            return Ok(product);
        }

        [HttpDelete("{id}")]
        [Authorize(Roles = "Admin")] // staff can view and sell products, but not change prices or stock
        public async Task<IActionResult> Delete(int id)
        {
            var product = await _db.Products.FindAsync(id);
            if (product == null) return NotFound();
            product.IsActive = false;
            await _db.SaveChangesAsync();
            return NoContent();
        }
    }
}

using GroceryBilling.Api.Data;
using GroceryBilling.Api.DTOs;
using GroceryBilling.Api.Models;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GroceryBilling.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class SalesController : ControllerBase
    {
        private readonly AppDbContext _db;
        public SalesController(AppDbContext db) => _db = db;

        private int? CurrentUserId =>
            int.TryParse(User.FindFirstValue("uid"), out var id) ? id : null;

        [HttpPost]
        public async Task<IActionResult> CreateSale(CreateSaleDto dto)
        {
            if (dto.Items == null || dto.Items.Count == 0)
                return BadRequest("Sale must have at least one item.");

            var customerId = dto.CustomerId ?? 1; // default to Walk-in Customer
            var customer = await _db.Customers.FindAsync(customerId);
            if (customer == null) return NotFound("Customer not found");

            var sale = new Sale
            {
                CustomerId = customerId,
                PriceTypeUsed = dto.PriceType,
                SaleDate = DateTime.UtcNow,
                PaymentMode = dto.PaymentMode,
                CreatedByUserId = CurrentUserId,
                CreatedByUsername = User.Identity?.Name
            };

            decimal total = 0;

            foreach (var line in dto.Items)
            {
                if (line.Quantity <= 0)
                    return BadRequest($"Quantity must be positive for product {line.ProductId}");

                var product = await _db.Products.FindAsync(line.ProductId);
                if (product == null || !product.IsActive)
                    return BadRequest($"Product {line.ProductId} not found");

                // Note: insufficient stock is only a warning at add-to-cart time on the frontend.
                // We don't block the sale here — stock is allowed to go negative, which then
                // clearly shows how much is oversold and needs restocking.

                var basePrice = dto.PriceType == CustomerType.Wholesale
                    ? product.WholesalePrice
                    : product.RetailPrice;

                decimal lineSubtotal;
                decimal unitPriceUsed;

                if (product.UnitType == UnitType.Loose)
                {
                    unitPriceUsed = basePrice; // per-kg
                    lineSubtotal = (basePrice / 1000m) * line.Quantity;
                }
                else
                {
                    unitPriceUsed = basePrice;
                    lineSubtotal = basePrice * line.Quantity;
                }

                lineSubtotal = Math.Round(lineSubtotal, 2);

                sale.Items.Add(new SaleItem
                {
                    ProductId = product.Id,
                    Quantity = line.Quantity,
                    UnitPriceUsed = unitPriceUsed,
                    Subtotal = lineSubtotal
                });

                product.StockQty -= line.Quantity;
                total += lineSubtotal;
            }

            sale.TotalAmount = total;
            // Round-off is decided entirely here, not by the client: round to the nearest whole rupee.
            var finalAmount = Math.Round(total, 0, MidpointRounding.AwayFromZero);
            sale.RoundOffAdjustment = finalAmount - total;
            sale.FinalAmount = finalAmount;
            sale.AmountPaid = dto.AmountPaid;

            var diff = sale.FinalAmount - dto.AmountPaid; // positive = due, negative = change owed to customer

            if (diff <= 0)
            {
                sale.PaymentStatus = PaymentStatus.Paid;
                sale.ChangeReturned = diff < 0 ? -diff : 0;
            }
            else
            {
                sale.PaymentStatus = dto.AmountPaid > 0 ? PaymentStatus.PartiallyPaid : PaymentStatus.Unpaid;
                customer.RunningBalance += diff;
                sale.ChangeReturned = 0;
            }

            _db.Sales.Add(sale);
            await _db.SaveChangesAsync();

            return Ok(new
            {
                sale.Id,
                sale.SaleDate,
                sale.TotalAmount,
                sale.RoundOffAdjustment,
                sale.FinalAmount,
                sale.AmountPaid,
                AmountDue = diff > 0 ? diff : 0,
                sale.ChangeReturned,
                sale.PaymentStatus,
                sale.PaymentMode,
                CustomerBalanceAfter = customer.RunningBalance,
                Items = sale.Items
            });
        }

        // Admin only: full sales history across all staff
        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetAll([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        {
            var query = _db.Sales
                .Include(s => s.Customer)
                .Include(s => s.Items).ThenInclude(i => i.Product)
                .AsQueryable();

            if (from.HasValue) query = query.Where(s => s.SaleDate >= from.Value);
            if (to.HasValue) query = query.Where(s => s.SaleDate <= to.Value);

            var sales = await query.OrderByDescending(s => s.SaleDate).ToListAsync();
            return Ok(sales);
        }

        [HttpGet("{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetById(int id)
        {
            var sale = await _db.Sales
                .Include(s => s.Customer)
                .Include(s => s.Items).ThenInclude(i => i.Product)
                .FirstOrDefaultAsync(s => s.Id == id);

            if (sale == null) return NotFound();
            return Ok(sale);
        }

        // Any logged-in user: only the sales THEY made today (lets staff review/void their own mistakes
        // without seeing anyone else's sales or any revenue totals).
        [HttpGet("my-recent")]
        public async Task<IActionResult> MyRecent()
        {
            var uid = CurrentUserId;
            var start = DateTime.Now.Date.ToUniversalTime();
            var sales = await _db.Sales
                .Where(s => s.CreatedByUserId == uid && s.SaleDate >= start)
                .OrderByDescending(s => s.SaleDate)
                .Select(s => new
                {
                    s.Id,
                    s.SaleDate,
                    CustomerName = s.Customer != null ? s.Customer.Name : "Walk-in Customer",
                    s.FinalAmount,
                    s.PaymentMode,
                    s.IsVoided,
                    ItemCount = s.Items.Count
                })
                .ToListAsync();
            return Ok(sales);
        }

        // Void a sale: reverses stock deduction and any customer balance impact.
        // The sale row is kept (IsVoided = true) so it still appears in history, marked as voided.
        [HttpPost("{id}/void")]
        public async Task<IActionResult> VoidSale(int id, VoidSaleDto dto)
        {
            var sale = await _db.Sales
                .Include(s => s.Items)
                .Include(s => s.Customer)
                .FirstOrDefaultAsync(s => s.Id == id);

            if (sale == null) return NotFound();
            if (sale.IsVoided) return BadRequest("Sale is already voided.");

            // Admin can void any sale. Staff can void only sales they made themselves, and only today's.
            if (!User.IsInRole("Admin"))
            {
                if (sale.CreatedByUserId != CurrentUserId)
                    return StatusCode(403, "You can only void sales that you created.");
                if (sale.SaleDate.ToLocalTime().Date != DateTime.Now.Date)
                    return StatusCode(403, "Staff can only void sales made today. Please ask the admin.");
            }

            // Restore stock for each item
            foreach (var item in sale.Items)
            {
                var product = await _db.Products.FindAsync(item.ProductId);
                if (product != null)
                    product.StockQty += item.Quantity;
            }

            // Reverse any effect on customer balance: if the sale had added to the balance
            // (diff > 0 case), subtract it back out.
            var due = sale.FinalAmount - sale.AmountPaid;
            if (due > 0 && sale.Customer != null)
            {
                sale.Customer.RunningBalance -= due;
            }

            sale.IsVoided = true;
            sale.VoidedAt = DateTime.UtcNow;
            sale.VoidReason = dto.Reason;

            await _db.SaveChangesAsync();
            return Ok(new { sale.Id, sale.IsVoided, sale.VoidedAt, sale.VoidReason });
        }

        // Admin only: dashboard financials
        [HttpGet("summary/daily")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DailySummary([FromQuery] DateTime date)
        {
            var start = date.Date;
            var end = start.AddDays(1);

            var sales = await _db.Sales
                .Where(s => s.SaleDate >= start && s.SaleDate < end && !s.IsVoided)
                .ToListAsync();

            return Ok(new
            {
                Date = start,
                TotalSales = sales.Count,
                TotalRevenue = sales.Sum(s => s.FinalAmount),
                // "Collected" = money actually retained toward the bill, capped at the bill total —
                // excludes any excess handed back to the customer as change.
                TotalCollected = sales.Sum(s => Math.Min(s.AmountPaid, s.FinalAmount)),
                TotalOutstanding = sales.Sum(s => Math.Max(s.FinalAmount - s.AmountPaid, 0))
            });
        }
    }
}

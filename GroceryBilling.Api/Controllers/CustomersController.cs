using GroceryBilling.Api.Data;
using GroceryBilling.Api.DTOs;
using GroceryBilling.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GroceryBilling.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class CustomersController : ControllerBase
    {
        private readonly AppDbContext _db;
        public CustomersController(AppDbContext db) => _db = db;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] string? search, [FromQuery] bool? creditOnly)
        {
            var query = _db.Customers.Where(c => c.IsActive).AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.ToLower();
                query = query.Where(c => c.Name.ToLower().Contains(term)
                    || (c.Phone != null && c.Phone.Contains(term)));
            }

            if (creditOnly == true)
                query = query.Where(c => c.IsCreditCustomer);

            return Ok(await query.OrderBy(c => c.Name).ToListAsync());
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            var customer = await _db.Customers.FindAsync(id);
            if (customer == null) return NotFound();
            return Ok(customer);
        }

        [HttpPost]
        public async Task<IActionResult> Create(Customer customer)
        {
            if (string.IsNullOrWhiteSpace(customer.Name))
                return BadRequest("Customer name is required.");

            customer.Name = customer.Name.Trim();
            customer.Phone = string.IsNullOrWhiteSpace(customer.Phone) ? null : customer.Phone.Trim();
            customer.Id = 0;
            customer.RunningBalance = 0;
            customer.CreatedAt = DateTime.UtcNow;
            _db.Customers.Add(customer);
            await _db.SaveChangesAsync();
            return CreatedAtAction(nameof(GetById), new { id = customer.Id }, customer);
        }

        [HttpPut("{id}")]
        [Authorize(Roles = "Admin")] // staff can add customers and take payments, but not edit or remove them
        public async Task<IActionResult> Update(int id, Customer updated)
        {
            var customer = await _db.Customers.FindAsync(id);
            if (customer == null) return NotFound();
            if (id == 1) return BadRequest("Cannot edit the default Walk-in Customer.");
            if (string.IsNullOrWhiteSpace(updated.Name))
                return BadRequest("Customer name is required.");

            customer.Name = updated.Name.Trim();
            customer.Phone = string.IsNullOrWhiteSpace(updated.Phone) ? null : updated.Phone.Trim();
            customer.CustomerType = updated.CustomerType;
            customer.IsCreditCustomer = updated.IsCreditCustomer;

            await _db.SaveChangesAsync();
            return Ok(customer);
        }

        [HttpPost("payments")]
        public async Task<IActionResult> RecordPayment(CreatePaymentDto dto)
        {
            var customer = await _db.Customers.FindAsync(dto.CustomerId);
            if (customer == null) return NotFound("Customer not found");
            if (dto.Amount <= 0) return BadRequest("Amount must be positive");

            var payment = new Payment
            {
                CustomerId = dto.CustomerId,
                Amount = dto.Amount,
                Note = dto.Note,
                PaymentDate = DateTime.UtcNow
            };
            _db.Payments.Add(payment);

            customer.RunningBalance -= dto.Amount;

            await _db.SaveChangesAsync();
            return Ok(new { customer.Id, customer.RunningBalance });
        }

        // Soft-remove a customer. Blocked while they still owe (or are owed) money so nothing gets lost.
        [HttpDelete("{id}")]
        [Authorize(Roles = "Admin")] // staff can add customers and take payments, but not edit or remove them
        public async Task<IActionResult> Delete(int id)
        {
            if (id == 1) return BadRequest("Cannot remove the default Walk-in Customer.");
            var customer = await _db.Customers.FindAsync(id);
            if (customer == null) return NotFound();
            if (customer.RunningBalance != 0)
                return BadRequest($"{customer.Name} still has a balance of {customer.RunningBalance:0.00}. Clear it before removing this customer.");

            customer.IsActive = false;
            await _db.SaveChangesAsync();
            return NoContent();
        }

        // Customer statement: every (non-voided) bill and every payment in date order,
        // with the running balance after each line.
        [HttpGet("{id}/ledger")]
        public async Task<IActionResult> GetLedger(int id)
        {
            var customer = await _db.Customers.FindAsync(id);
            if (customer == null) return NotFound();

            var sales = await _db.Sales
                .Where(s => s.CustomerId == id && !s.IsVoided)
                .Select(s => new { s.Id, s.SaleDate, s.FinalAmount, s.AmountPaid, s.PaymentMode })
                .ToListAsync();

            var payments = await _db.Payments
                .Where(p => p.CustomerId == id)
                .Select(p => new { p.Id, p.PaymentDate, p.Amount, p.Note })
                .ToListAsync();

            // SQLite returns dates without a time-zone marker; they are stored as UTC, so say so
            // explicitly, otherwise the browser would show them shifted.
            static DateTime Utc(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);

            var rows = new List<(DateTime Date, string Type, int Ref, decimal Billed, decimal Paid, decimal Effect, string? Note, string? Mode)>();

            foreach (var s in sales)
            {
                var due = Math.Max(s.FinalAmount - s.AmountPaid, 0);
                rows.Add((Utc(s.SaleDate), "Sale", s.Id, s.FinalAmount,
                          Math.Min(s.AmountPaid, s.FinalAmount), due, null, s.PaymentMode.ToString()));
            }
            foreach (var pay in payments)
            {
                rows.Add((Utc(pay.PaymentDate), "Payment", pay.Id, 0m, pay.Amount, -pay.Amount, pay.Note, null));
            }

            decimal running = 0;
            var entries = new List<object>();
            foreach (var row in rows.OrderBy(x => x.Date))
            {
                running += row.Effect;
                entries.Add(new
                {
                    row.Type,
                    row.Ref,
                    row.Date,
                    row.Billed,
                    row.Paid,
                    row.Effect,
                    BalanceAfter = running,
                    row.Note,
                    row.Mode
                });
            }

            return Ok(new
            {
                customer.Id,
                customer.Name,
                customer.RunningBalance,
                Entries = entries
            });
        }
    }
}

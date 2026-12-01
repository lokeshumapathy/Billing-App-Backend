using GroceryBilling.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace GroceryBilling.Api.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        public DbSet<Product> Products => Set<Product>();
        public DbSet<Customer> Customers => Set<Customer>();
        public DbSet<Sale> Sales => Set<Sale>();
        public DbSet<SaleItem> SaleItems => Set<SaleItem>();
        public DbSet<Payment> Payments => Set<Payment>();
        public DbSet<HeldBill> HeldBills => Set<HeldBill>();
        public DbSet<User> Users => Set<User>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Product>().Property(p => p.WholesalePrice).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Product>().Property(p => p.RetailPrice).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Product>().Property(p => p.StockQty).HasColumnType("decimal(18,3)");

            modelBuilder.Entity<Customer>().Property(c => c.RunningBalance).HasColumnType("decimal(18,2)");

            modelBuilder.Entity<Sale>().Property(s => s.TotalAmount).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Sale>().Property(s => s.RoundOffAdjustment).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Sale>().Property(s => s.FinalAmount).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Sale>().Property(s => s.AmountPaid).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Sale>().Property(s => s.ChangeReturned).HasColumnType("decimal(18,2)");

            modelBuilder.Entity<SaleItem>().Property(si => si.Quantity).HasColumnType("decimal(18,3)");
            modelBuilder.Entity<SaleItem>().Property(si => si.UnitPriceUsed).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<SaleItem>().Property(si => si.Subtotal).HasColumnType("decimal(18,2)");

            modelBuilder.Entity<Payment>().Property(p => p.Amount).HasColumnType("decimal(18,2)");

            // Seed the default "Walk-in Customer" for anonymous cash sales — always Id = 1
            modelBuilder.Entity<Customer>().HasData(new Customer
            {
                Id = 1,
                Name = "Walk-in Customer",
                CustomerType = CustomerType.Retail,
                IsCreditCustomer = false,
                RunningBalance = 0,
                IsActive = true,
                CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            });

            // Default admin login: username "admin", password "admin123".
            // Anyone who signs in with it is forced to choose a new password first (see PasswordPolicy).
            modelBuilder.Entity<User>().HasData(new User
            {
                Id = 1,
                Username = "admin",
                FullName = "Shop Owner",
                Role = UserRole.Admin,
                PasswordHash = "Mq3En6EPYT8mDWk7UBg7FOXfz7YdBsIOoVyWq4D6vew=",
                PasswordSalt = "14VHLxIuU5TTCL5qNNGcCQ==",
                IsActive = true,
                CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            });
        }
    }
}

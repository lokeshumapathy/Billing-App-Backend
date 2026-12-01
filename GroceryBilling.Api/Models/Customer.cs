namespace GroceryBilling.Api.Models
{
    public enum CustomerType
    {
        Retail,
        Wholesale
    }

    public class Customer
    {
        public int Id { get; set; }

        // "Walk-in Customer" is seeded as Id=1 for anonymous/cash sales.
        public string Name { get; set; } = string.Empty;
        public string? Phone { get; set; }

        public CustomerType CustomerType { get; set; } = CustomerType.Retail;

        // True for customers who buy on credit / pay monthly.
        public bool IsCreditCustomer { get; set; } = false;

        // Running balance: how much this customer currently owes.
        public decimal RunningBalance { get; set; } = 0;

        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}

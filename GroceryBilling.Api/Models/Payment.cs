namespace GroceryBilling.Api.Models
{
    // Records a payment a credit customer makes against their running balance.
    public class Payment
    {
        public int Id { get; set; }
        public int CustomerId { get; set; }
        public Customer? Customer { get; set; }

        public decimal Amount { get; set; }
        public DateTime PaymentDate { get; set; } = DateTime.UtcNow;
        public string? Note { get; set; }
    }
}

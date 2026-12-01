namespace GroceryBilling.Api.Models
{
    // Represents a bill that was started but not completed — "parked" so staff
    // can serve another customer and come back to it later. Stock is NOT deducted
    // until the held bill is resumed and actually completed as a Sale.
    public class HeldBill
    {
        public int Id { get; set; }

        public int? CustomerId { get; set; }
        public Customer? Customer { get; set; }

        public Models.CustomerType PriceType { get; set; } = Models.CustomerType.Retail;

        // Cart contents serialized as JSON: [{ "productId": 1, "quantity": 250 }, ...]
        // Kept simple (no separate table) since this is a temporary, short-lived record.
        public string ItemsJson { get; set; } = "[]";

        public string? Note { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}

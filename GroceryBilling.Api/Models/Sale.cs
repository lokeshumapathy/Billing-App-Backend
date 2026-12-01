namespace GroceryBilling.Api.Models
{
    public enum PaymentStatus
    {
        Paid,           // fully paid at time of sale
        PartiallyPaid,
        Unpaid          // full amount added to customer's running balance
    }

    public enum PaymentMode
    {
        Cash,
        UPI,
        Card,
        BankTransfer
    }

    public class Sale
    {
        public int Id { get; set; }
        public DateTime SaleDate { get; set; } = DateTime.UtcNow;

        public int CustomerId { get; set; }
        public Customer? Customer { get; set; }

        // Which price list was used for this sale
        public CustomerType PriceTypeUsed { get; set; } = CustomerType.Retail;

        // Sum of all line item subtotals, before round-off
        public decimal TotalAmount { get; set; }

        // Manual round-off adjustment (+/-), e.g. -0.50 to round 750.50 down to 750.00
        public decimal RoundOffAdjustment { get; set; } = 0;

        // TotalAmount + RoundOffAdjustment — the actual amount owed
        public decimal FinalAmount { get; set; }

        public decimal AmountPaid { get; set; }
        public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Paid;
        public PaymentMode PaymentMode { get; set; } = PaymentMode.Cash;

        // Change handed back to the customer, if AmountPaid > FinalAmount
        public decimal ChangeReturned { get; set; } = 0;

        // Void support — voided sales are excluded from reports and reverse stock/balance effects
        public bool IsVoided { get; set; } = false;
        public DateTime? VoidedAt { get; set; }
        public string? VoidReason { get; set; }

        // Who billed this sale (used so Staff can void only their own sales)
        public int? CreatedByUserId { get; set; }
        public string? CreatedByUsername { get; set; }

        public List<SaleItem> Items { get; set; } = new();
    }

    public class SaleItem
    {
        public int Id { get; set; }

        public int SaleId { get; set; }
        public Sale? Sale { get; set; }

        public int ProductId { get; set; }
        public Product? Product { get; set; }

        // For Packed: number of pieces. For Loose: quantity in grams.
        public decimal Quantity { get; set; }

        // Snapshot of the unit price used at time of sale (per piece or per kg)
        public decimal UnitPriceUsed { get; set; }

        public decimal Subtotal { get; set; }
    }
}

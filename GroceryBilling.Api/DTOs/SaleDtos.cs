using GroceryBilling.Api.Models;

namespace GroceryBilling.Api.DTOs
{
    public class CreateSaleItemDto
    {
        public int ProductId { get; set; }
        // Pieces for Packed products, grams for Loose products
        public decimal Quantity { get; set; }
    }

    public class CreateSaleDto
    {
        // Omit or send null/1 for anonymous walk-in sale
        public int? CustomerId { get; set; }

        public CustomerType PriceType { get; set; } = CustomerType.Retail;

        public List<CreateSaleItemDto> Items { get; set; } = new();

        // How much cash/UPI/etc. the customer is handing over right now.
        public decimal AmountPaid { get; set; }

        public PaymentMode PaymentMode { get; set; } = PaymentMode.Cash;
    }

    public class CreatePaymentDto
    {
        public int CustomerId { get; set; }
        public decimal Amount { get; set; }
        public string? Note { get; set; }
    }

    public class VoidSaleDto
    {
        public string? Reason { get; set; }
    }

    // Held bill DTOs
    public class HeldBillItemDto
    {
        public int ProductId { get; set; }
        public decimal Quantity { get; set; }
    }

    public class CreateHeldBillDto
    {
        public int? CustomerId { get; set; }
        public CustomerType PriceType { get; set; } = CustomerType.Retail;
        public List<HeldBillItemDto> Items { get; set; } = new();
        public string? Note { get; set; }
    }
}

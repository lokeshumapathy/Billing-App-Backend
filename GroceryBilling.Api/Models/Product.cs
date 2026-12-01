namespace GroceryBilling.Api.Models
{
    public enum UnitType
    {
        Packed,  // sold by piece/unit
        Loose    // sold by weight (kg/g)
    }

    public class Product
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;

        public UnitType UnitType { get; set; } = UnitType.Packed;

        // For Packed: "piece", "box", etc. For Loose: "kg"
        public string UnitLabel { get; set; } = "piece";

        // For Packed items: price per piece. For Loose items: price per kg.
        public decimal WholesalePrice { get; set; }
        public decimal RetailPrice { get; set; }

        // For Packed items: stock in pieces. For Loose items: stock in grams.
        public decimal StockQty { get; set; }

        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}

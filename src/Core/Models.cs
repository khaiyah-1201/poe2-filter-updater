namespace Poe2Multitool;

/// <summary>One priced item. IconUrl is its picture. Price is in Exalted Orbs; Listings is how many were for sale, or traded for things sold in bulk.</summary>
public sealed record PricedItem(string Name, string BaseType, string Category, bool IsUnique, double Price, int Listings, string? IconUrl = null);

public sealed record League(string Name, bool IsCurrent);

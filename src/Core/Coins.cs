namespace Poe2Multitool;

/// <summary>What a Divine and a Chaos Orb cost in Exalted Orbs, which is what prices are in. Chaos is 0 while nobody has priced it.</summary>
public readonly record struct Coins(double Divine, double Chaos)
{
    public const string InDivine = "Divine", InChaos = "Chaos", InExalted = "Exalted";
    public static readonly string[] Units = { InDivine, InChaos, InExalted };

    // Prices arrive rounded, by up to 2% for something worth one Exalted Orb.
    const double AlmostOne = 0.98;

    /// <summary>What one orb is worth in Exalted Orbs. A new league may not have a Chaos Orb price yet, so then a usual one is taken.</summary>
    public double Worth(string unit) => unit switch { InDivine => Divine, InChaos => Chaos > 0 ? Chaos : Divine / 25, _ => 1 };

    public bool AtLeast(double price, double amount, string unit) => price >= amount * Worth(unit) * AlmostOne;

    /// <summary>The orb worth most after the Divine: Chaos, or Exalted early in a league while that is the dearer one.</summary>
    public string Second => Chaos > 1 ? InChaos : InExalted;

    /// <summary>The other one, or null while nobody has priced a Chaos Orb.</summary>
    public string? Third => Chaos > 1 ? InExalted : Chaos > 0 ? InChaos : null;

    /// <summary>The largest orb the price is worth at least one of.</summary>
    public string Unit(double price) => Divine > 0 && AtLeast(price, 1, InDivine) ? InDivine : Third is { } t && !AtLeast(price, 1, Second) ? t : Second;

    public string Text(double price) { var u = Unit(price); return $"{Number(price / Worth(u))} {u}"; }

    public string Short(double price) { var u = Unit(price); return $"{Number(price / Worth(u))} {u switch { InDivine => "div", InChaos => "c", _ => "ex" }}"; }

    static string Number(double v) => v >= 9.95 ? v.ToString("N0") : v >= 0.05 ? v.ToString("0.#") : "<0.1";

    /// <summary>Turns less than one of an orb into whole ones of a smaller orb.</summary>
    public (double Amount, string Unit) Whole(double amount, string unit)
    {
        if (amount >= 1 || unit != InDivine || Divine <= 0 || Chaos <= 0) return (amount, unit);
        var price = amount * Worth(unit);
        var to = Unit(price);
        return (Math.Max(1, Math.Round(price / Worth(to))), to);
    }
}

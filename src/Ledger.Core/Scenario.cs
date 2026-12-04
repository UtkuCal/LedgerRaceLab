namespace Ledger.Core;

public record Scenario(string Name, int AccountCount, long InitialBalance)
{
    public static readonly Scenario Hot  = new("hot",  10,     100_000);
    public static readonly Scenario Cold = new("cold", 10_000, 100_000);

    public static Scenario FromName(string name) => name switch
    {
        "hot"  => Hot,
        "cold" => Cold,
        _ => throw new ArgumentException($"Bilinmeyen senaryo: {name}. 'hot' veya 'cold' kullan.")
    };
}
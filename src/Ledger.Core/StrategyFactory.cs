using Ledger.Core.Strategies;

namespace Ledger.Core;

public static class StrategyFactory
{
    public static ITransferStrategy Create(int mode, int raceDelayMs = 0) => mode switch
    {
        1 => new UnsafeStrategy(raceDelayMs),
        _ => throw new ArgumentException($"Mod {mode} henüz eklenmedi.")
    };
}
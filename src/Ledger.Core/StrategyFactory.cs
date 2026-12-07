using Ledger.Core.Strategies;

namespace Ledger.Core;

public static class StrategyFactory
{
    public static ITransferStrategy Create(int mode, int raceDelayMs = 0, LockOrder lockOrder = LockOrder.Sorted) => mode switch
    {
        1 => new UnsafeStrategy(raceDelayMs),
        2 => new PessimisticStrategy(lockOrder, raceDelayMs),
        3 => new AtomicStrategy(raceDelayMs),
        4 => new SerializableStrategy(raceDelayMs),
        _ => throw new ArgumentException($"Mode {mode} is not supported. Use 1-4.")
    };

    public static LockOrder ParseLockOrder(string value) => value switch
    {
        "sorted" => LockOrder.Sorted,
        "naive" => LockOrder.Naive,
        _ => throw new ArgumentException($"Unknown lock order: {value}. Use 'sorted' or 'naive'.")
    };
}

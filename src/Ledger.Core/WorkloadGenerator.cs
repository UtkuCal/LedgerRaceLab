namespace Ledger.Core;

public static class WorkloadGenerator
{
    public const long MinAmount = 1;
    public const long MaxAmount = 5_000;

    public static IReadOnlyList<Transfer> Generate(int count, int accountCount, int seed)
    {
        if (accountCount < 2)
        {
            throw new ArgumentException("Transfer için en az 2 hesap gerekir.", nameof(accountCount));
        }

        var random = new Random(seed);
        var transfers = new Transfer[count];

        for (int i = 0; i < count; i++)
        {
            int from = random.Next(1, accountCount + 1);
            int to = random.Next(1, accountCount);
            if (to >= from)
            {
                to++;
            }

            long amount = random.NextInt64(MinAmount, MaxAmount + 1);
            transfers[i] = new Transfer(from, to, amount);
        }

        return transfers;
    }
}
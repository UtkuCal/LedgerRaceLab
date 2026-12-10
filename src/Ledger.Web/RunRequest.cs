using Ledger.Core;

namespace Ledger.Web;

public record RunRequest(
    int? Mode,
    bool All = false,
    string Scenario = "hot",
    int Repeat = 1,
    int Transfers = 20_000,
    int Concurrency = 32,
    int Seed = 42,
    int RaceDelayMs = 0,
    string LockOrder = "sorted")
{
    public const int MaxConcurrency = 48;
    public const int MaxNaiveTransfers = 2_000;

    public string? Validate()
    {
        if (!All && Mode is not (>= 1 and <= 4))
        {
            return "Mode must be between 1 and 4, or set 'all' to true.";
        }
        if (Scenario is not ("hot" or "cold"))
        {
            return "Scenario must be 'hot' or 'cold'.";
        }
        if (LockOrder is not ("sorted" or "naive"))
        {
            return "LockOrder must be 'sorted' or 'naive'.";
        }
        if (Repeat is < 1 or > 10)
        {
            return "Repeat must be between 1 and 10.";
        }
        if (Transfers is < 1 or > 200_000)
        {
            return "Transfers must be between 1 and 200,000.";
        }
        if (Concurrency is < 1 or > MaxConcurrency)
        {
            return $"Concurrency must be between 1 and {MaxConcurrency}.";
        }
        if (RaceDelayMs is < 0 or > 1_000)
        {
            return "RaceDelayMs must be between 0 and 1,000.";
        }
        if (LockOrder == "naive" && (All || Mode == 2) && Transfers > MaxNaiveTransfers)
        {
            return $"Naive lock order is limited to {MaxNaiveTransfers:N0} transfers because of deadlock waits.";
        }
        return null;
    }

    public IReadOnlyList<(ExperimentOptions Options, int RepeatIndex)> BuildPlan()
    {
        Scenario scenario = Ledger.Core.Scenario.FromName(Scenario);
        LockOrder lockOrder = StrategyFactory.ParseLockOrder(LockOrder);
        IEnumerable<int> modes = All ? [1, 2, 3, 4] : [Mode!.Value];

        var plan = new List<(ExperimentOptions, int)>();
        foreach (int mode in modes)
        {
            var options = new ExperimentOptions(mode, scenario, Transfers, Concurrency, Seed, RaceDelayMs, lockOrder);
            for (int repeatIndex = 1; repeatIndex <= Repeat; repeatIndex++)
            {
                plan.Add((options, repeatIndex));
            }
        }
        return plan;
    }
}

public record ResetRequest(string Scenario = "hot");

using System.Globalization;
using System.Text;
using Ledger.Core;

try
{
    if (args.Length == 0)
    {
        PrintUsage();
        return 1;
    }

    switch (args[0])
    {
        case "reset":
        {
            Scenario scenario = Scenario.FromName(GetOption(args, "--scenario") ?? "hot");

            await using var dataSource = Database.CreateDataSource();
            await DbReset.ResetAsync(dataSource, scenario);

            Console.WriteLine(
                $"Scenario '{scenario.Name}' ready: {scenario.AccountCount} accounts, " +
                $"{scenario.InitialBalance} cents each.");
            return 0;
        }

        case "verify":
        {
            await using var dataSource = Database.CreateDataSource();

            string? scenarioName = GetOption(args, "--scenario");
            Scenario scenario = scenarioName is null
                ? await AccountQueries.DetectScenarioAsync(dataSource)
                : Scenario.FromName(scenarioName);

            Console.WriteLine($"Scenario: {scenario.Name}");
            VerificationResult result = await Verifier.VerifyAsync(dataSource, scenario);

            PrintVerification(result);
            return result.IsConsistent ? 0 : 2;
        }

        case "workload":
        {
            Scenario scenario = Scenario.FromName(GetOption(args, "--scenario") ?? "hot");
            int count = int.Parse(GetOption(args, "--count") ?? "10");
            int seed = int.Parse(GetOption(args, "--seed") ?? "42");

            foreach (Transfer t in WorkloadGenerator.Generate(count, scenario.AccountCount, seed))
            {
                Console.WriteLine($"{t.FromId,6} -> {t.ToId,-6} {t.Amount,6} cents");
            }
            return 0;
        }

        case "run" when args.Contains("--all"):
        {
            int repeat = int.Parse(GetOption(args, "--repeat") ?? "3");
            int transferCount = int.Parse(GetOption(args, "--transfers") ?? "20000");
            int concurrency = int.Parse(GetOption(args, "--concurrency") ?? "32");
            int seed = int.Parse(GetOption(args, "--seed") ?? "42");

            await using var dataSource = Database.CreateDataSource();
            Guid batchId = Guid.NewGuid();

            Console.WriteLine(
                $"All modes · 2 scenarios · 1 warm-up + {repeat} measured runs · {transferCount} transfers · " +
                $"concurrency: {concurrency} · seed: {seed}");
            Console.WriteLine($"Batch: {batchId}");
            Console.WriteLine();

            foreach (Scenario scenario in new[] { Scenario.Hot, Scenario.Cold })
            {
                for (int mode = 1; mode <= 4; mode++)
                {
                    var options = new ExperimentOptions(mode, scenario, transferCount, concurrency, seed);

                    for (int repeatIndex = 0; repeatIndex <= repeat; repeatIndex++)
                    {
                        string label = repeatIndex == 0 ? "warm-up" : $"run {repeatIndex}/{repeat}";
                        Console.Write($"  [{scenario.Name,-4}] Mode {mode} · {label,-8} ... ");

                        ExperimentResult result = await ExperimentRunner.RunOnceAsync(
                            dataSource, options, batchId, repeatIndex, "cli");

                        Console.WriteLine(
                            $"{result.Run.ThroughputTps,6:F0} tx/s · {result.Run.CommittedTps,6:F0} committed/s · p99 {result.Run.P99Ms,7:F1} ms · " +
                            $"failed {result.Run.Failed,5} · " +
                            (result.Verification.IsConsistent
                                ? "CONSISTENT"
                                : $"CORRUPTED (drift {result.Verification.MoneyDrift})"));
                    }
                }
                Console.WriteLine();
            }

            Console.WriteLine("Done. For a summary: ledger-bench report");
            return 0;
        }

        case "run":
        {
            int mode = int.Parse(GetOption(args, "--mode") ?? throw new ArgumentException("--mode is required (1-4), or use --all."));
            var options = new ExperimentOptions(
                Mode: mode,
                Scenario: Scenario.FromName(GetOption(args, "--scenario") ?? "hot"),
                TransferCount: int.Parse(GetOption(args, "--transfers") ?? "20000"),
                Concurrency: int.Parse(GetOption(args, "--concurrency") ?? "32"),
                Seed: int.Parse(GetOption(args, "--seed") ?? "42"),
                RaceDelayMs: int.Parse(GetOption(args, "--race-delay") ?? "0"),
                LockOrder: StrategyFactory.ParseLockOrder(GetOption(args, "--lock-order") ?? "sorted"));

            await using var dataSource = Database.CreateDataSource();

            Console.WriteLine(
                $"Mode {options.Mode} · scenario: {options.Scenario.Name} · {options.TransferCount} transfers · " +
                $"concurrency: {options.Concurrency} · seed: {options.Seed} · race delay: {options.RaceDelayMs} ms");

            ExperimentResult result = await ExperimentRunner.RunOnceAsync(
                dataSource, options, Guid.NewGuid(), repeatIndex: 1, source: "cli",
                done =>
                {
                    if (done % 1000 == 0 || done == options.TransferCount)
                    {
                        Console.Write($"\r  Progress: {done}/{options.TransferCount}");
                    }
                });
            Console.WriteLine();

            Console.WriteLine($"Strategy: {result.StrategyName}");
            PrintRun(result.Run);
            PrintVerification(result.Verification);
            return result.Verification.IsConsistent ? 0 : 2;
        }

        case "report":
        {
            await using var dataSource = Database.CreateDataSource();
            IReadOnlyList<ModeSummary> summaries = await ResultStore.GetLatestBatchSummaryAsync(dataSource);

            if (summaries.Count == 0)
            {
                Console.WriteLine("No saved results. Run first: ledger-bench run --all");
                return 1;
            }

            string report = BuildReport(summaries);
            string? outPath = GetOption(args, "--out");

            if (outPath is null)
            {
                Console.Write(report);
            }
            else
            {
                File.WriteAllText(outPath, report, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                Console.WriteLine($"Report saved: {outPath}");
            }
            return 0;
        }

        default:
            Console.WriteLine($"Unknown command: {args[0]}");
            PrintUsage();
            return 1;
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 1;
}

static string? GetOption(string[] args, string name)
{
    int index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

static void PrintRun(RunResult r)
{
    Console.WriteLine();
    Console.WriteLine($"Committed                       : {r.Committed}");
    Console.WriteLine($"Rejected (insufficient funds)   : {r.Rejected}");
    Console.WriteLine($"Failed                          : {r.Failed}");
    Console.WriteLine($"Deadlocks                       : {r.Deadlocks}");
    Console.WriteLine($"Serialization failures (40001)  : {r.SerializationFailures}");
    Console.WriteLine($"Retries                         : {r.Retries}");
    Console.WriteLine($"Duration                        : {r.Elapsed.TotalSeconds:F2} s");
    Console.WriteLine($"Throughput                      : {r.ThroughputTps:F0} transfers/s");
    Console.WriteLine($"Goodput                         : {r.CommittedTps:F0} committed/s");
    Console.WriteLine($"Latency p50 / p95 / p99         : {r.P50Ms:F1} / {r.P95Ms:F1} / {r.P99Ms:F1} ms");
    if (r.FirstError is not null)
    {
        Console.WriteLine($"First error                     : {r.FirstError}");
    }
    Console.WriteLine();
}

static void PrintVerification(VerificationResult r)
{
    Console.WriteLine($"Money drift (cents)             : {r.MoneyDrift}");
    Console.WriteLine($"Negative balances               : {r.NegativeAccounts}");
    Console.WriteLine($"Accounts not matching ledger    : {r.LedgerMismatches}");
    Console.WriteLine(r.IsConsistent ? "Result: CONSISTENT" : "Result: CORRUPTED");
}

static string BuildReport(IReadOnlyList<ModeSummary> summaries)
{
    string[] modeNames = ["", "Unprotected", "FOR UPDATE", "Conditional UPDATE", "SERIALIZABLE + retry"];
    CultureInfo inv = CultureInfo.InvariantCulture;
    var sb = new StringBuilder();

    sb.AppendLine("Median of the measured runs (warm-up excluded). Throughput counts every finished transfer;");
    sb.AppendLine("committed/s (goodput) counts only the transfers that were committed.");
    sb.AppendLine();

    foreach (var group in summaries.GroupBy(s => s.Scenario))
    {
        sb.AppendLine($"### Scenario `{group.Key}`");
        sb.AppendLine();
        sb.AppendLine("| Mode | Consistent runs | Median \\|drift\\| (cents) | Committed | Failed | Retries | Deadlocks | Throughput (tx/s) | Committed/s | p99 (ms) |");
        sb.AppendLine("|------|----------------:|----------------------:|----------:|-------:|--------:|----------:|------------------:|------------:|---------:|");

        foreach (ModeSummary s in group)
        {
            sb.AppendLine(string.Format(inv,
                "| {0} · {1} | {2} / {3} | {4:N0} | {5:N0} | {6:N0} | {7:N0} | {8:N0} | {9:N0} | {10:N0} | {11:F1} |",
                s.Mode, modeNames[s.Mode], s.ConsistentRuns, s.Runs, s.MedianAbsMoneyDrift,
                s.MedianCommitted, s.MedianFailed, s.MedianRetries, s.MedianDeadlocks,
                s.MedianThroughputTps, s.MedianCommittedTps, s.MedianP99Ms));
        }
        sb.AppendLine();
    }

    return sb.ToString();
}

static void PrintUsage()
{
    Console.WriteLine("Usage:");
    Console.WriteLine("  ledger-bench reset    --scenario hot|cold");
    Console.WriteLine("  ledger-bench verify   [--scenario hot|cold]   (detected from the account count if omitted)");
    Console.WriteLine("  ledger-bench workload --scenario hot|cold [--count 10] [--seed 42]");
    Console.WriteLine("  ledger-bench run      --mode 1|2|3|4 --scenario hot|cold [--transfers 20000]");
    Console.WriteLine("                        [--concurrency 32] [--seed 42] [--race-delay 0]");
    Console.WriteLine("                        [--lock-order sorted|naive]   (Mode 2 only)");
    Console.WriteLine("  ledger-bench run      --all [--repeat 3] [--transfers 20000] [--concurrency 32] [--seed 42]");
    Console.WriteLine("  ledger-bench report   [--out results/summary.md]");
}

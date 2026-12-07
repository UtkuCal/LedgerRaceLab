using System.Globalization;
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
                $"'{scenario.Name}' senaryosu hazır: {scenario.AccountCount} hesap, " +
                $"her biri {scenario.InitialBalance} kuruş.");
            return 0;
        }

        case "verify":
        {
            Scenario scenario = Scenario.FromName(GetOption(args, "--scenario") ?? "hot");

            await using var dataSource = Database.CreateDataSource();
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
                Console.WriteLine($"{t.FromId,6} -> {t.ToId,-6} {t.Amount,6} kuruş");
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
                $"Tüm modlar · 2 senaryo · 1 ısınma + {repeat} ölçüm · {transferCount} transfer · " +
                $"eşzamanlılık: {concurrency} · seed: {seed}");
            Console.WriteLine($"Batch: {batchId}");
            Console.WriteLine();

            foreach (Scenario scenario in new[] { Scenario.Hot, Scenario.Cold })
            {
                for (int mode = 1; mode <= 4; mode++)
                {
                    var options = new ExperimentOptions(mode, scenario, transferCount, concurrency, seed);

                    for (int repeatIndex = 0; repeatIndex <= repeat; repeatIndex++)
                    {
                        string label = repeatIndex == 0 ? "ısınma" : $"ölçüm {repeatIndex}/{repeat}";
                        Console.Write($"  [{scenario.Name,-4}] Mod {mode} · {label,-10} ... ");

                        ExperimentResult result = await ExperimentRunner.RunOnceAsync(
                            dataSource, options, batchId, repeatIndex, "cli");

                        Console.WriteLine(
                            $"{result.Run.ThroughputTps,6:F0} tx/s · p99 {result.Run.P99Ms,7:F1} ms · " +
                            $"başarısız {result.Run.Failed,5} · " +
                            (result.Verification.IsConsistent
                                ? "TUTARLI"
                                : $"BOZUK (fark {result.Verification.MoneyDrift})"));
                    }
                }
                Console.WriteLine();
            }

            Console.WriteLine("Bitti. Özet için: ledger-bench report");
            return 0;
        }

        case "run":
        {
            int mode = int.Parse(GetOption(args, "--mode") ?? throw new ArgumentException("--mode gerekli (1-4) ya da --all."));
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
                $"Mod {options.Mode} · senaryo: {options.Scenario.Name} · {options.TransferCount} transfer · " +
                $"eşzamanlılık: {options.Concurrency} · seed: {options.Seed} · gecikme: {options.RaceDelayMs} ms");

            ExperimentResult result = await ExperimentRunner.RunOnceAsync(
                dataSource, options, Guid.NewGuid(), repeatIndex: 1, source: "cli",
                done =>
                {
                    if (done % 1000 == 0 || done == options.TransferCount)
                    {
                        Console.Write($"\r  İlerleme: {done}/{options.TransferCount}");
                    }
                });
            Console.WriteLine();

            Console.WriteLine($"Strateji: {result.StrategyName}");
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
                Console.WriteLine("Kayıtlı sonuç yok. Önce: ledger-bench run --all");
                return 1;
            }

            PrintReport(summaries);
            return 0;
        }

        default:
            Console.WriteLine($"Bilinmeyen komut: {args[0]}");
            PrintUsage();
            return 1;
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Hata: {ex.Message}");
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
    Console.WriteLine($"Başarılı (committed)            : {r.Committed}");
    Console.WriteLine($"Reddedildi (yetersiz bakiye)    : {r.Rejected}");
    Console.WriteLine($"Hata (failed)                   : {r.Failed}");
    Console.WriteLine($"Deadlock                        : {r.Deadlocks}");
    Console.WriteLine($"Serileştirme hatası (40001)     : {r.SerializationFailures}");
    Console.WriteLine($"Tekrar deneme                   : {r.Retries}");
    Console.WriteLine($"Süre                            : {r.Elapsed.TotalSeconds:F2} sn");
    Console.WriteLine($"Throughput                      : {r.ThroughputTps:F0} transfer/sn");
    Console.WriteLine($"Gecikme p50 / p95 / p99         : {r.P50Ms:F1} / {r.P95Ms:F1} / {r.P99Ms:F1} ms");
    if (r.FirstError is not null)
    {
        Console.WriteLine($"İlk hata                        : {r.FirstError}");
    }
    Console.WriteLine();
}

static void PrintVerification(VerificationResult r)
{
    Console.WriteLine($"Para farkı (money_drift)        : {r.MoneyDrift}");
    Console.WriteLine($"Eksi bakiyeli hesap             : {r.NegativeAccounts}");
    Console.WriteLine($"Deftere uymayan hesap           : {r.LedgerMismatches}");
    Console.WriteLine(r.IsConsistent ? "Sonuç: TUTARLI" : "Sonuç: BOZUK");
}

static void PrintReport(IReadOnlyList<ModeSummary> summaries)
{
    string[] modeNames = ["", "Unprotected", "FOR UPDATE", "Conditional UPDATE", "SERIALIZABLE + retry"];
    CultureInfo inv = CultureInfo.InvariantCulture;

    Console.WriteLine("Median of the measured runs (warm-up excluded).");
    Console.WriteLine();

    foreach (var group in summaries.GroupBy(s => s.Scenario))
    {
        Console.WriteLine($"### Scenario `{group.Key}`");
        Console.WriteLine();
        Console.WriteLine("| Mode | Consistent runs | Median \\|drift\\| (kuruş) | Committed | Failed | Retries | Deadlocks | Throughput (tx/s) | p99 (ms) |");
        Console.WriteLine("|------|----------------:|----------------------:|----------:|-------:|--------:|----------:|------------------:|---------:|");

        foreach (ModeSummary s in group)
        {
            Console.WriteLine(string.Format(inv,
                "| {0} · {1} | {2} / {3} | {4:N0} | {5:N0} | {6:N0} | {7:N0} | {8:N0} | {9:N0} | {10:F1} |",
                s.Mode, modeNames[s.Mode], s.ConsistentRuns, s.Runs, s.MedianAbsMoneyDrift,
                s.MedianCommitted, s.MedianFailed, s.MedianRetries, s.MedianDeadlocks,
                s.MedianThroughputTps, s.MedianP99Ms));
        }
        Console.WriteLine();
    }
}

static void PrintUsage()
{
    Console.WriteLine("Kullanım:");
    Console.WriteLine("  ledger-bench reset    --scenario hot|cold");
    Console.WriteLine("  ledger-bench verify   --scenario hot|cold");
    Console.WriteLine("  ledger-bench workload --scenario hot|cold [--count 10] [--seed 42]");
    Console.WriteLine("  ledger-bench run      --mode 1|2|3|4 --scenario hot|cold [--transfers 20000]");
    Console.WriteLine("                        [--concurrency 32] [--seed 42] [--race-delay 0]");
    Console.WriteLine("                        [--lock-order sorted|naive]   (yalnızca Mod 2)");
    Console.WriteLine("  ledger-bench run      --all [--repeat 3] [--transfers 20000] [--concurrency 32] [--seed 42]");
    Console.WriteLine("  ledger-bench report");
}

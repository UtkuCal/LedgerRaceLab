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

        case "run":
        {
            int mode = int.Parse(GetOption(args, "--mode") ?? throw new ArgumentException("--mode gerekli (1-4)."));
            Scenario scenario = Scenario.FromName(GetOption(args, "--scenario") ?? "hot");
            int transferCount = int.Parse(GetOption(args, "--transfers") ?? "20000");
            int concurrency = int.Parse(GetOption(args, "--concurrency") ?? "32");
            int seed = int.Parse(GetOption(args, "--seed") ?? "42");
            int raceDelayMs = int.Parse(GetOption(args, "--race-delay") ?? "0");
            LockOrder lockOrder = StrategyFactory.ParseLockOrder(GetOption(args, "--lock-order") ?? "sorted");

            ITransferStrategy strategy = StrategyFactory.Create(mode, raceDelayMs, lockOrder);
            IReadOnlyList<Transfer> transfers = WorkloadGenerator.Generate(transferCount, scenario.AccountCount, seed);

            await using var dataSource = Database.CreateDataSource();
            await DbReset.ResetAsync(dataSource, scenario);

            Console.WriteLine(
                $"Mod {strategy.Mode} ({strategy.Name}) · senaryo: {scenario.Name} · " +
                $"{transferCount} transfer · eşzamanlılık: {concurrency} · seed: {seed} · gecikme: {raceDelayMs} ms");

            RunResult run = await BenchmarkRunner.RunAsync(
                dataSource, strategy, transfers, concurrency,
                done =>
                {
                    if (done % 1000 == 0 || done == transferCount)
                    {
                        Console.Write($"\r  İlerleme: {done}/{transferCount}");
                    }
                });
            Console.WriteLine();

            VerificationResult verification = await Verifier.VerifyAsync(dataSource, scenario);

            PrintRun(run);
            PrintVerification(verification);
            return verification.IsConsistent ? 0 : 2;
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

static void PrintUsage()
{
    Console.WriteLine("Kullanım:");
    Console.WriteLine("  ledger-bench reset    --scenario hot|cold");
    Console.WriteLine("  ledger-bench verify   --scenario hot|cold");
    Console.WriteLine("  ledger-bench workload --scenario hot|cold [--count 10] [--seed 42]");
    Console.WriteLine("  ledger-bench run      --mode 1|2|3|4 --scenario hot|cold [--transfers 20000]");
    Console.WriteLine("                        [--concurrency 32] [--seed 42] [--race-delay 0]");
    Console.WriteLine("                        [--lock-order sorted|naive]   (yalnızca Mod 2)");
}

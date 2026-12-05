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
}
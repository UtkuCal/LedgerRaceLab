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
            string scenarioName = GetOption(args, "--scenario") ?? "hot";
            Scenario scenario = Scenario.FromName(scenarioName);

            await using var dataSource = Database.CreateDataSource();
            await DbReset.ResetAsync(dataSource, scenario);

            Console.WriteLine(
                $"'{scenario.Name}' senaryosu hazır: {scenario.AccountCount} hesap, " +
                $"her biri {scenario.InitialBalance} kuruş.");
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

static void PrintUsage()
{
    Console.WriteLine("Kullanım:");
    Console.WriteLine("  ledger-bench reset --scenario hot|cold");
}
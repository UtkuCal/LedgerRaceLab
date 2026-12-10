using Npgsql;

namespace Ledger.Core;

public record AccountBalance(int AccountId, long Balance);

public record AccountSnapshot(int AccountCount, long TotalBalance, long ExpectedTotal, IReadOnlyList<AccountBalance> Accounts)
{
    public long MoneyDrift => TotalBalance - ExpectedTotal;
}

public static class AccountQueries
{
    public static async Task<Scenario> DetectScenarioAsync(NpgsqlDataSource dataSource)
    {
        await using var conn = await dataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand("SELECT COUNT(*) FROM accounts;", conn);
        long accountCount = Convert.ToInt64(await cmd.ExecuteScalarAsync());

        return Scenario.FromAccountCount(accountCount)
            ?? throw new InvalidOperationException(
                $"The accounts table has {accountCount} rows, which matches no scenario. Run 'reset' first.");
    }

    public static async Task<AccountSnapshot> GetSnapshotAsync(NpgsqlDataSource dataSource, int limit = 20)
    {
        await using var conn = await dataSource.OpenConnectionAsync();

        int accountCount;
        long totalBalance;
        await using (var totals = new NpgsqlCommand(
            "SELECT COUNT(*)::int, COALESCE(SUM(balance), 0)::bigint FROM accounts;", conn))
        await using (var reader = await totals.ExecuteReaderAsync())
        {
            await reader.ReadAsync();
            accountCount = reader.GetInt32(0);
            totalBalance = reader.GetInt64(1);
        }

        var accounts = new List<AccountBalance>();
        await using (var list = new NpgsqlCommand(
            "SELECT account_id, balance FROM accounts ORDER BY account_id LIMIT @limit;", conn))
        {
            list.Parameters.AddWithValue("limit", limit);
            await using var reader = await list.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                accounts.Add(new AccountBalance(reader.GetInt32(0), reader.GetInt64(1)));
            }
        }

        long initialBalance = Scenario.FromAccountCount(accountCount)?.InitialBalance ?? Scenario.Hot.InitialBalance;
        long expectedTotal = accountCount * initialBalance;
        return new AccountSnapshot(accountCount, totalBalance, expectedTotal, accounts);
    }
}

using Npgsql;

namespace Ledger.Core;

public record VerificationResult(long MoneyDrift, int NegativeAccounts, int LedgerMismatches)
{
    public bool IsConsistent => MoneyDrift == 0 && NegativeAccounts == 0 && LedgerMismatches == 0;
}

public static class Verifier
{
    public static async Task<VerificationResult> VerifyAsync(NpgsqlDataSource dataSource, Scenario scenario)
    {
        await using var conn = await dataSource.OpenConnectionAsync();

        long expectedTotal = scenario.AccountCount * scenario.InitialBalance;

        long actualTotal = await ScalarAsync(conn,
            "SELECT COALESCE(SUM(balance), 0)::bigint FROM accounts;");

        long negativeAccounts = await ScalarAsync(conn,
            "SELECT COUNT(*) FROM accounts WHERE balance < 0;");

        long ledgerMismatches = await ScalarAsync(conn,
            """
            SELECT COUNT(*) FROM accounts a
            LEFT JOIN (SELECT to_id   AS id, SUM(amount) AS s FROM transfers GROUP BY to_id)   i ON i.id = a.account_id
            LEFT JOIN (SELECT from_id AS id, SUM(amount) AS s FROM transfers GROUP BY from_id) o ON o.id = a.account_id
            WHERE a.balance <> @initial + COALESCE(i.s, 0) - COALESCE(o.s, 0);
            """,
            ("initial", scenario.InitialBalance));

        return new VerificationResult(
            MoneyDrift: actualTotal - expectedTotal,
            NegativeAccounts: (int)negativeAccounts,
            LedgerMismatches: (int)ledgerMismatches);
    }

    private static async Task<long> ScalarAsync(
        NpgsqlConnection conn, string sql, params (string Name, object Value)[] parameters)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.AddWithValue(name, value);
        }

        object? result = await cmd.ExecuteScalarAsync();
        return Convert.ToInt64(result);
    }
}
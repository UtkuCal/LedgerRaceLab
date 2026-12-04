using Npgsql;

namespace Ledger.Core;

public static class DbReset
{
    public static async Task ResetAsync(NpgsqlDataSource dataSource, Scenario scenario)
    {
        await using var conn = await dataSource.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();

        await using (var truncate = new NpgsqlCommand(
            "TRUNCATE transfers, accounts RESTART IDENTITY;", conn, tx))
        {
            await truncate.ExecuteNonQueryAsync();
        }

        await using (var insert = new NpgsqlCommand(
            """
            INSERT INTO accounts (account_id, balance)
            SELECT g, @balance FROM generate_series(1, @count) AS g;
            """, conn, tx))
        {
            insert.Parameters.AddWithValue("balance", scenario.InitialBalance);
            insert.Parameters.AddWithValue("count", scenario.AccountCount);
            await insert.ExecuteNonQueryAsync();
        }

        await tx.CommitAsync();
    }
}
using Npgsql;

namespace Ledger.Core;

public static class TransferSql
{
    public static async Task<long> ReadBalanceAsync(NpgsqlConnection conn, NpgsqlTransaction tx, int accountId)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT balance FROM accounts WHERE account_id = @id;", conn, tx);
        cmd.Parameters.AddWithValue("id", accountId);
        object? result = await cmd.ExecuteScalarAsync();
        return Convert.ToInt64(result);
    }

    public static async Task SetBalanceAsync(NpgsqlConnection conn, NpgsqlTransaction tx, int accountId, long balance)
    {
        await using var cmd = new NpgsqlCommand(
            "UPDATE accounts SET balance = @balance WHERE account_id = @id;", conn, tx);
        cmd.Parameters.AddWithValue("balance", balance);
        cmd.Parameters.AddWithValue("id", accountId);
        await cmd.ExecuteNonQueryAsync();
    }

    public static async Task<long> LockAndReadBalanceAsync(NpgsqlConnection conn, NpgsqlTransaction tx, int accountId)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT balance FROM accounts WHERE account_id = @id FOR UPDATE;", conn, tx);
        cmd.Parameters.AddWithValue("id", accountId);
        object? result = await cmd.ExecuteScalarAsync();
        return Convert.ToInt64(result);
    }

    public static async Task AddToBalanceAsync(NpgsqlConnection conn, NpgsqlTransaction tx, int accountId, long delta)
    {
        await using var cmd = new NpgsqlCommand(
            "UPDATE accounts SET balance = balance + @delta WHERE account_id = @id;", conn, tx);
        cmd.Parameters.AddWithValue("delta", delta);
        cmd.Parameters.AddWithValue("id", accountId);
        await cmd.ExecuteNonQueryAsync();
    }

    public static async Task<bool> TryDebitAsync(NpgsqlConnection conn, NpgsqlTransaction tx, int accountId, long amount)
    {
        await using var cmd = new NpgsqlCommand(
            """
            UPDATE accounts SET balance = balance - @amount
            WHERE account_id = @id AND balance >= @amount;
            """, conn, tx);
        cmd.Parameters.AddWithValue("amount", amount);
        cmd.Parameters.AddWithValue("id", accountId);
        return await cmd.ExecuteNonQueryAsync() == 1;
    }

    public static async Task InsertTransferAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Transfer transfer, int mode)
    {
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO transfers (from_id, to_id, amount, mode)
            VALUES (@from, @to, @amount, @mode);
            """, conn, tx);
        cmd.Parameters.AddWithValue("from", transfer.FromId);
        cmd.Parameters.AddWithValue("to", transfer.ToId);
        cmd.Parameters.AddWithValue("amount", transfer.Amount);
        cmd.Parameters.AddWithValue("mode", (short)mode);
        await cmd.ExecuteNonQueryAsync();
    }

    public static bool IsDeadlock(PostgresException ex) => ex.SqlState == "40P01";

    public static bool IsSerializationFailure(PostgresException ex) => ex.SqlState == "40001";
}

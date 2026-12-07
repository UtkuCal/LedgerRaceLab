using Npgsql;

namespace Ledger.Core.Strategies;

public sealed class UnsafeStrategy(int raceDelayMs = 0) : ITransferStrategy
{
    public int Mode => 1;
    public string Name => "Unprotected";

    public async Task<TransferResult> ExecuteAsync(NpgsqlDataSource dataSource, Transfer transfer)
    {
        try
        {
            await using var conn = await dataSource.OpenConnectionAsync();
            await using var tx = await conn.BeginTransactionAsync();

            if (!await ReadModifyWriteAsync(conn, tx, transfer, Mode, raceDelayMs))
            {
                await tx.RollbackAsync();
                return new TransferResult(TransferOutcome.Rejected);
            }

            await tx.CommitAsync();
            return new TransferResult(TransferOutcome.Committed);
        }
        catch (PostgresException ex) when (TransferSql.IsDeadlock(ex))
        {
            return new TransferResult(TransferOutcome.Failed, Deadlocks: 1, Error: ex.Message);
        }
    }

    internal static async Task<bool> ReadModifyWriteAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Transfer transfer, int mode, int raceDelayMs)
    {
        long fromBalance = await TransferSql.ReadBalanceAsync(conn, tx, transfer.FromId);
        long toBalance = await TransferSql.ReadBalanceAsync(conn, tx, transfer.ToId);

        if (fromBalance < transfer.Amount)
        {
            return false;
        }

        if (raceDelayMs > 0)
        {
            await Task.Delay(raceDelayMs);
        }

        long newFromBalance = fromBalance - transfer.Amount;
        long newToBalance = toBalance + transfer.Amount;

        if (transfer.FromId < transfer.ToId)
        {
            await TransferSql.SetBalanceAsync(conn, tx, transfer.FromId, newFromBalance);
            await TransferSql.SetBalanceAsync(conn, tx, transfer.ToId, newToBalance);
        }
        else
        {
            await TransferSql.SetBalanceAsync(conn, tx, transfer.ToId, newToBalance);
            await TransferSql.SetBalanceAsync(conn, tx, transfer.FromId, newFromBalance);
        }

        await TransferSql.InsertTransferAsync(conn, tx, transfer, mode);
        return true;
    }
}

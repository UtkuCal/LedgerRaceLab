using Npgsql;

namespace Ledger.Core.Strategies;

public sealed class PessimisticStrategy(LockOrder lockOrder = LockOrder.Sorted, int raceDelayMs = 0) : ITransferStrategy
{
    public int Mode => 2;
    public string Name => lockOrder == LockOrder.Sorted ? "FOR UPDATE (sorted)" : "FOR UPDATE (naive)";

    public async Task<TransferResult> ExecuteAsync(NpgsqlDataSource dataSource, Transfer transfer)
    {
        try
        {
            await using var conn = await dataSource.OpenConnectionAsync();
            await using var tx = await conn.BeginTransactionAsync();

            int firstId = transfer.FromId;
            int secondId = transfer.ToId;
            if (lockOrder == LockOrder.Sorted && firstId > secondId)
            {
                (firstId, secondId) = (secondId, firstId);
            }

            long firstBalance = await TransferSql.LockAndReadBalanceAsync(conn, tx, firstId);
            long secondBalance = await TransferSql.LockAndReadBalanceAsync(conn, tx, secondId);
            long fromBalance = firstId == transfer.FromId ? firstBalance : secondBalance;

            if (fromBalance < transfer.Amount)
            {
                await tx.RollbackAsync();
                return new TransferResult(TransferOutcome.Rejected);
            }

            if (raceDelayMs > 0)
            {
                await Task.Delay(raceDelayMs);
            }

            await TransferSql.AddToBalanceAsync(conn, tx, transfer.FromId, -transfer.Amount);
            await TransferSql.AddToBalanceAsync(conn, tx, transfer.ToId, transfer.Amount);
            await TransferSql.InsertTransferAsync(conn, tx, transfer, Mode);

            await tx.CommitAsync();
            return new TransferResult(TransferOutcome.Committed);
        }
        catch (PostgresException ex) when (TransferSql.IsDeadlock(ex))
        {
            return new TransferResult(TransferOutcome.Failed, Deadlocks: 1, Error: ex.Message);
        }
    }
}

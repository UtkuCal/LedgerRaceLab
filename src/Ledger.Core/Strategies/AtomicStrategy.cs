using Npgsql;

namespace Ledger.Core.Strategies;

public sealed class AtomicStrategy(int raceDelayMs = 0) : ITransferStrategy
{
    public int Mode => 3;
    public string Name => "Atomik koşullu UPDATE";

    public async Task<TransferResult> ExecuteAsync(NpgsqlDataSource dataSource, Transfer transfer)
    {
        try
        {
            await using var conn = await dataSource.OpenConnectionAsync();
            await using var tx = await conn.BeginTransactionAsync();

            bool debited;
            if (transfer.FromId < transfer.ToId)
            {
                debited = await TransferSql.TryDebitAsync(conn, tx, transfer.FromId, transfer.Amount);
                if (debited)
                {
                    await DelayAsync();
                    await TransferSql.AddToBalanceAsync(conn, tx, transfer.ToId, transfer.Amount);
                }
            }
            else
            {
                await TransferSql.AddToBalanceAsync(conn, tx, transfer.ToId, transfer.Amount);
                await DelayAsync();
                debited = await TransferSql.TryDebitAsync(conn, tx, transfer.FromId, transfer.Amount);
            }

            if (!debited)
            {
                await tx.RollbackAsync();
                return new TransferResult(TransferOutcome.Rejected);
            }

            await TransferSql.InsertTransferAsync(conn, tx, transfer, Mode);

            await tx.CommitAsync();
            return new TransferResult(TransferOutcome.Committed);
        }
        catch (PostgresException ex) when (TransferSql.IsDeadlock(ex))
        {
            return new TransferResult(TransferOutcome.Failed, Deadlocks: 1, Error: ex.Message);
        }
    }

    private Task DelayAsync() => raceDelayMs > 0 ? Task.Delay(raceDelayMs) : Task.CompletedTask;
}

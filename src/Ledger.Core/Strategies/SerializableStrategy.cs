using System.Data;
using Npgsql;

namespace Ledger.Core.Strategies;

public sealed class SerializableStrategy(int raceDelayMs = 0, int maxRetries = 5) : ITransferStrategy
{
    public int Mode => 4;
    public string Name => "SERIALIZABLE + retry";

    public async Task<TransferResult> ExecuteAsync(NpgsqlDataSource dataSource, Transfer transfer)
    {
        int retries = 0;
        int deadlocks = 0;
        int serializationFailures = 0;

        while (true)
        {
            try
            {
                await using var conn = await dataSource.OpenConnectionAsync();
                await using var tx = await conn.BeginTransactionAsync(IsolationLevel.Serializable);

                if (!await UnsafeStrategy.ReadModifyWriteAsync(conn, tx, transfer, Mode, raceDelayMs))
                {
                    await tx.RollbackAsync();
                    return new TransferResult(TransferOutcome.Rejected, retries, deadlocks, serializationFailures);
                }

                await tx.CommitAsync();
                return new TransferResult(TransferOutcome.Committed, retries, deadlocks, serializationFailures);
            }
            catch (PostgresException ex) when (TransferSql.IsSerializationFailure(ex) || TransferSql.IsDeadlock(ex))
            {
                if (TransferSql.IsDeadlock(ex))
                {
                    deadlocks++;
                }
                else
                {
                    serializationFailures++;
                }

                if (retries >= maxRetries)
                {
                    return new TransferResult(
                        TransferOutcome.Failed, retries, deadlocks, serializationFailures, ex.Message);
                }

                retries++;
                await Task.Delay(Random.Shared.Next(1, 11));
            }
        }
    }
}

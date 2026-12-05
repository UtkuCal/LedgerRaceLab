using Npgsql;

namespace Ledger.Core;

public interface ITransferStrategy
{
    int Mode { get; }
    string Name { get; }
    Task<TransferResult> ExecuteAsync(NpgsqlDataSource dataSource, Transfer transfer);
}
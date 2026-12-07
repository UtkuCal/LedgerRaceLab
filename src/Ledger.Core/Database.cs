using Npgsql;

namespace Ledger.Core;

public static class Database
{
    public static NpgsqlDataSource CreateDataSource()
    {
        string? connectionString = Environment.GetEnvironmentVariable("LEDGER_DB");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "LEDGER_DB environment variable not found. Example: " +
                "setx LEDGER_DB \"Host=localhost;Port=5432;Database=ledger;Username=postgres;Password=...\"");
        }

        return NpgsqlDataSource.Create(connectionString);
    }
}

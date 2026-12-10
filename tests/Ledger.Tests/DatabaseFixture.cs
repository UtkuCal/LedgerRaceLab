using Npgsql;

namespace Ledger.Tests;

public sealed class DatabaseFixture : IAsyncLifetime
{
    public const string TestDatabase = "ledger_test";

    public NpgsqlDataSource DataSource { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        string baseConnectionString = Environment.GetEnvironmentVariable("LEDGER_DB")
            ?? throw new InvalidOperationException(
                "LEDGER_DB environment variable not found. Integration tests use the same server " +
                $"with a separate '{TestDatabase}' database.");

        await EnsureDatabaseExistsAsync(baseConnectionString);

        var testConnection = new NpgsqlConnectionStringBuilder(baseConnectionString) { Database = TestDatabase };
        DataSource = NpgsqlDataSource.Create(testConnection.ConnectionString);

        await RecreateSchemaAsync();
    }

    public async Task DisposeAsync()
    {
        await DataSource.DisposeAsync();
    }

    private static async Task EnsureDatabaseExistsAsync(string baseConnectionString)
    {
        var adminConnection = new NpgsqlConnectionStringBuilder(baseConnectionString) { Database = "postgres" };
        await using var adminSource = NpgsqlDataSource.Create(adminConnection.ConnectionString);
        await using var conn = await adminSource.OpenConnectionAsync();

        await using var exists = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @name;", conn);
        exists.Parameters.AddWithValue("name", TestDatabase);
        if (await exists.ExecuteScalarAsync() is null)
        {
            await using var create = new NpgsqlCommand($"CREATE DATABASE {TestDatabase};", conn);
            await create.ExecuteNonQueryAsync();
        }
    }

    private async Task RecreateSchemaAsync()
    {
        await using var conn = await DataSource.OpenConnectionAsync();

        await using (var check = new NpgsqlCommand("SELECT current_database();", conn))
        {
            string? database = (string?)await check.ExecuteScalarAsync();
            if (database != TestDatabase)
            {
                throw new InvalidOperationException($"Refusing to recreate tables in '{database}'.");
            }
        }

        await using (var drop = new NpgsqlCommand("DROP TABLE IF EXISTS transfers, accounts, benchmark_runs;", conn))
        {
            await drop.ExecuteNonQueryAsync();
        }

        string schema = await File.ReadAllTextAsync(FindSchemaFile());
        await using var apply = new NpgsqlCommand(schema, conn);
        await apply.ExecuteNonQueryAsync();
    }

    private static string FindSchemaFile()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, "sql", "schema.sql");
            if (File.Exists(candidate))
            {
                return candidate;
            }
            directory = directory.Parent;
        }
        throw new FileNotFoundException("Could not find sql/schema.sql above the test output folder.");
    }
}

[CollectionDefinition("database")]
public class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
}

using Ledger.Core;
using Npgsql;

namespace Ledger.Tests;

[Collection("database")]
public class VerifierIntegrationTests(DatabaseFixture db)
{
    [Fact]
    public async Task Reset_CreatesScenarioAccounts()
    {
        await DbReset.ResetAsync(db.DataSource, Scenario.Cold);

        AccountSnapshot snapshot = await AccountQueries.GetSnapshotAsync(db.DataSource);

        Assert.Equal(Scenario.Cold.AccountCount, snapshot.AccountCount);
        Assert.Equal(Scenario.Cold.AccountCount * Scenario.Cold.InitialBalance, snapshot.TotalBalance);
    }

    [Fact]
    public async Task Verifier_DetectsManualCorruption()
    {
        await DbReset.ResetAsync(db.DataSource, Scenario.Hot);
        await using (var conn = await db.DataSource.OpenConnectionAsync())
        await using (var cmd = new NpgsqlCommand("UPDATE accounts SET balance = balance + 500 WHERE account_id = 1;", conn))
        {
            await cmd.ExecuteNonQueryAsync();
        }

        VerificationResult verification = await Verifier.VerifyAsync(db.DataSource, Scenario.Hot);

        Assert.Equal(500, verification.MoneyDrift);
        Assert.Equal(1, verification.LedgerMismatches);
        Assert.False(verification.IsConsistent);
    }

    [Fact]
    public async Task ExperimentRunner_SavesRunToBenchmarkRuns()
    {
        var options = new ExperimentOptions(Mode: 3, Scenario: Scenario.Hot, TransferCount: 500, Concurrency: 8);
        Guid batchId = Guid.NewGuid();

        await ExperimentRunner.RunOnceAsync(db.DataSource, options, batchId, repeatIndex: 1, source: "test");

        await using var conn = await db.DataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT COUNT(*) FROM benchmark_runs WHERE batch_id = @batch AND mode = 3 AND source = 'test';", conn);
        cmd.Parameters.AddWithValue("batch", batchId);
        Assert.Equal(1L, Convert.ToInt64(await cmd.ExecuteScalarAsync()));
    }
}

using Ledger.Core;

namespace Ledger.Tests;

[Collection("database")]
public class StrategyIntegrationTests(DatabaseFixture db)
{
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task SafeModes_KeepLedgerConsistent_UnderContention(int mode)
    {
        await DbReset.ResetAsync(db.DataSource, Scenario.Hot);
        var transfers = WorkloadGenerator.Generate(3_000, Scenario.Hot.AccountCount, seed: 42);

        RunResult run = await BenchmarkRunner.RunAsync(
            db.DataSource, StrategyFactory.Create(mode), transfers, concurrency: 32);
        VerificationResult verification = await Verifier.VerifyAsync(db.DataSource, Scenario.Hot);

        Assert.True(verification.IsConsistent,
            $"Mode {mode}: drift {verification.MoneyDrift}, mismatched accounts {verification.LedgerMismatches}");
        Assert.True(run.Committed > 0);
    }

    [Fact]
    public async Task UnprotectedMode_CorruptsLedger_UnderContention()
    {
        await DbReset.ResetAsync(db.DataSource, Scenario.Hot);
        var transfers = WorkloadGenerator.Generate(10_000, Scenario.Hot.AccountCount, seed: 42);

        await BenchmarkRunner.RunAsync(db.DataSource, StrategyFactory.Create(1), transfers, concurrency: 32);
        VerificationResult verification = await Verifier.VerifyAsync(db.DataSource, Scenario.Hot);

        Assert.False(verification.IsConsistent, "Mode 1 was expected to lose updates under contention.");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task Transfer_IsRejected_WhenBalanceIsInsufficient(int mode)
    {
        await DbReset.ResetAsync(db.DataSource, Scenario.Hot);
        var transfer = new Transfer(FromId: 1, ToId: 2, Amount: Scenario.Hot.InitialBalance + 1);

        TransferResult result = await StrategyFactory.Create(mode).ExecuteAsync(db.DataSource, transfer);
        AccountSnapshot snapshot = await AccountQueries.GetSnapshotAsync(db.DataSource);

        Assert.Equal(TransferOutcome.Rejected, result.Outcome);
        Assert.All(snapshot.Accounts, a => Assert.Equal(Scenario.Hot.InitialBalance, a.Balance));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task SingleTransfer_MovesMoneyBetweenAccounts(int mode)
    {
        await DbReset.ResetAsync(db.DataSource, Scenario.Hot);
        var transfer = new Transfer(FromId: 7, ToId: 3, Amount: 2_500);

        TransferResult result = await StrategyFactory.Create(mode).ExecuteAsync(db.DataSource, transfer);
        AccountSnapshot snapshot = await AccountQueries.GetSnapshotAsync(db.DataSource);

        Assert.Equal(TransferOutcome.Committed, result.Outcome);
        Assert.Equal(Scenario.Hot.InitialBalance - 2_500, snapshot.Accounts.Single(a => a.AccountId == 7).Balance);
        Assert.Equal(Scenario.Hot.InitialBalance + 2_500, snapshot.Accounts.Single(a => a.AccountId == 3).Balance);
        Assert.True((await Verifier.VerifyAsync(db.DataSource, Scenario.Hot)).IsConsistent);
    }
}

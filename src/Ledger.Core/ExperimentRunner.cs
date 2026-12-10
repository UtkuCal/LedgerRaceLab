using Npgsql;

namespace Ledger.Core;

public record ExperimentOptions(
    int Mode,
    Scenario Scenario,
    int TransferCount = 20_000,
    int Concurrency = 32,
    int Seed = 42,
    int RaceDelayMs = 0,
    LockOrder LockOrder = LockOrder.Sorted);

public record ExperimentResult(
    ExperimentOptions Options,
    string StrategyName,
    int RepeatIndex,
    RunResult Run,
    VerificationResult Verification);

public static class ExperimentRunner
{
    public static async Task<ExperimentResult> RunOnceAsync(
        NpgsqlDataSource dataSource,
        ExperimentOptions options,
        Guid batchId,
        int repeatIndex,
        string source,
        Action<int>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        ITransferStrategy strategy = StrategyFactory.Create(options.Mode, options.RaceDelayMs, options.LockOrder);
        IReadOnlyList<Transfer> transfers = WorkloadGenerator.Generate(
            options.TransferCount, options.Scenario.AccountCount, options.Seed);

        await DbReset.ResetAsync(dataSource, options.Scenario);

        RunResult run = await BenchmarkRunner.RunAsync(
            dataSource, strategy, transfers, options.Concurrency, onProgress, cancellationToken);

        VerificationResult verification = await Verifier.VerifyAsync(dataSource, options.Scenario);

        var result = new ExperimentResult(options, strategy.Name, repeatIndex, run, verification);
        await ResultStore.SaveAsync(dataSource, result, batchId, source);
        return result;
    }
}

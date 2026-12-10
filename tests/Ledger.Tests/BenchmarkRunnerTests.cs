using Ledger.Core;
using Npgsql;

namespace Ledger.Tests;

public class BenchmarkRunnerTests
{
    private sealed class CountingStrategy : ITransferStrategy
    {
        private int _calls;
        public int Calls => _calls;
        public int Mode => 0;
        public string Name => "counting";

        public async Task<TransferResult> ExecuteAsync(NpgsqlDataSource dataSource, Transfer transfer)
        {
            await Task.Yield();
            Interlocked.Increment(ref _calls);
            return new TransferResult(TransferOutcome.Committed);
        }
    }

    [Fact]
    public async Task Runner_ExecutesEveryTransferExactlyOnce()
    {
        var transfers = WorkloadGenerator.Generate(5_000, 10, seed: 42);
        var strategy = new CountingStrategy();

        RunResult result = await BenchmarkRunner.RunAsync(null!, strategy, transfers, concurrency: 32);

        Assert.Equal(5_000, strategy.Calls);
        Assert.Equal(5_000, result.Committed);
        Assert.Equal(0, result.Failed);
    }

    private sealed class AlternatingStrategy : ITransferStrategy
    {
        private int _calls;
        public int Mode => 0;
        public string Name => "alternating";

        public async Task<TransferResult> ExecuteAsync(NpgsqlDataSource dataSource, Transfer transfer)
        {
            await Task.Yield();
            return Interlocked.Increment(ref _calls) % 2 == 0
                ? new TransferResult(TransferOutcome.Committed)
                : new TransferResult(TransferOutcome.Failed);
        }
    }

    [Fact]
    public async Task Goodput_CountsOnlyCommittedTransfers()
    {
        var transfers = WorkloadGenerator.Generate(2_000, 10, seed: 42);

        RunResult result = await BenchmarkRunner.RunAsync(null!, new AlternatingStrategy(), transfers, concurrency: 8);

        Assert.Equal(1_000, result.Committed);
        Assert.Equal(1_000, result.Failed);
        Assert.True(Math.Abs(result.CommittedTps * 2 - result.ThroughputTps) < 1e-6 * result.ThroughputTps);
    }

    [Fact]
    public async Task Runner_StopsWhenCancelled()
    {
        var transfers = WorkloadGenerator.Generate(5_000, 10, seed: 42);
        var strategy = new CountingStrategy();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            BenchmarkRunner.RunAsync(null!, strategy, transfers, concurrency: 4, cancellationToken: cancellation.Token));

        Assert.Equal(0, strategy.Calls);
    }

    [Fact]
    public void Percentile_UsesNearestRank()
    {
        double[] values = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

        Assert.Equal(5.0, BenchmarkRunner.Percentile(values, 50));
        Assert.Equal(10.0, BenchmarkRunner.Percentile(values, 95));
        Assert.Equal(10.0, BenchmarkRunner.Percentile(values, 99));
    }
}

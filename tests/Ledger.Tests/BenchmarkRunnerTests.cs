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

    [Fact]
    public void Percentile_UsesNearestRank()
    {
        double[] values = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

        Assert.Equal(5.0, BenchmarkRunner.Percentile(values, 50));
        Assert.Equal(10.0, BenchmarkRunner.Percentile(values, 95));
        Assert.Equal(10.0, BenchmarkRunner.Percentile(values, 99));
    }
}
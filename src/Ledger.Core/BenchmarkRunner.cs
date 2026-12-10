using System.Diagnostics;
using Npgsql;

namespace Ledger.Core;

public record RunResult(
    int Committed,
    int Rejected,
    int Failed,
    int Retries,
    int Deadlocks,
    int SerializationFailures,
    TimeSpan Elapsed,
    double ThroughputTps,
    double CommittedTps,
    double P50Ms,
    double P95Ms,
    double P99Ms,
    string? FirstError);

public static class BenchmarkRunner
{
    public static async Task<RunResult> RunAsync(
        NpgsqlDataSource dataSource,
        ITransferStrategy strategy,
        IReadOnlyList<Transfer> transfers,
        int concurrency,
        Action<int>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        var results = new TransferResult[transfers.Count];
        var latenciesMs = new double[transfers.Count];
        int nextIndex = -1;
        int completed = 0;

        long start = Stopwatch.GetTimestamp();

        var workers = Enumerable.Range(0, concurrency)
            .Select(_ => Task.Run(async () =>
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    int i = Interlocked.Increment(ref nextIndex);
                    if (i >= transfers.Count)
                    {
                        break;
                    }

                    long t0 = Stopwatch.GetTimestamp();
                    TransferResult result;
                    try
                    {
                        result = await strategy.ExecuteAsync(dataSource, transfers[i]);
                    }
                    catch (Exception ex)
                    {
                        result = new TransferResult(TransferOutcome.Failed, Error: ex.Message);
                    }

                    latenciesMs[i] = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                    results[i] = result;

                    int done = Interlocked.Increment(ref completed);
                    onProgress?.Invoke(done);
                }
            }))
            .ToArray();

        await Task.WhenAll(workers);
        TimeSpan elapsed = Stopwatch.GetElapsedTime(start);

        cancellationToken.ThrowIfCancellationRequested();

        Array.Sort(latenciesMs);
        int committed = results.Count(r => r.Outcome == TransferOutcome.Committed);

        return new RunResult(
            Committed: committed,
            Rejected: results.Count(r => r.Outcome == TransferOutcome.Rejected),
            Failed: results.Count(r => r.Outcome == TransferOutcome.Failed),
            Retries: results.Sum(r => r.Retries),
            Deadlocks: results.Sum(r => r.Deadlocks),
            SerializationFailures: results.Sum(r => r.SerializationFailures),
            Elapsed: elapsed,
            ThroughputTps: transfers.Count / elapsed.TotalSeconds,
            CommittedTps: committed / elapsed.TotalSeconds,
            P50Ms: Percentile(latenciesMs, 50),
            P95Ms: Percentile(latenciesMs, 95),
            P99Ms: Percentile(latenciesMs, 99),
            FirstError: results.FirstOrDefault(r => r.Error is not null).Error);
    }

    public static double Percentile(double[] sortedValues, double percentile)
    {
        if (sortedValues.Length == 0)
        {
            return 0;
        }

        int rank = (int)Math.Ceiling(percentile / 100.0 * sortedValues.Length);
        return sortedValues[Math.Clamp(rank - 1, 0, sortedValues.Length - 1)];
    }
}

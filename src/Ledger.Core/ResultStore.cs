using Npgsql;

namespace Ledger.Core;

public record ModeSummary(
    string Scenario,
    int Mode,
    int Runs,
    int ConsistentRuns,
    double MedianAbsMoneyDrift,
    double MedianCommitted,
    double MedianFailed,
    double MedianRetries,
    double MedianDeadlocks,
    double MedianThroughputTps,
    double MedianCommittedTps,
    double MedianP99Ms);

public record RunRow(
    int RunId,
    string BatchId,
    string Source,
    int Mode,
    string Scenario,
    int RepeatIndex,
    int TransferCount,
    int Concurrency,
    int Committed,
    int Rejected,
    int Failed,
    int Retries,
    int Deadlocks,
    int SerializationFailures,
    long MoneyDrift,
    int NegativeAccounts,
    int LedgerMismatches,
    double ThroughputTps,
    double P50Ms,
    double P95Ms,
    double P99Ms,
    string ExecutedAt)
{
    public bool IsConsistent => MoneyDrift == 0 && NegativeAccounts == 0 && LedgerMismatches == 0;

    public double CommittedTps => TransferCount > 0 ? Committed * ThroughputTps / TransferCount : 0;
}

public static class ResultStore
{
    public static async Task SaveAsync(NpgsqlDataSource dataSource, ExperimentResult result, Guid batchId, string source)
    {
        ExperimentOptions o = result.Options;
        RunResult r = result.Run;
        VerificationResult v = result.Verification;

        await using var conn = await dataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            """
            INSERT INTO benchmark_runs (
                batch_id, source, mode, lock_order, scenario, repeat_index, seed,
                account_count, transfer_count, concurrency,
                committed, rejected, failed, retries, deadlocks, serialization_failures,
                money_drift, negative_accounts, ledger_mismatches,
                throughput_tps, p50_ms, p95_ms, p99_ms, race_delay_ms)
            VALUES (
                @batch_id, @source, @mode, @lock_order, @scenario, @repeat_index, @seed,
                @account_count, @transfer_count, @concurrency,
                @committed, @rejected, @failed, @retries, @deadlocks, @serialization_failures,
                @money_drift, @negative_accounts, @ledger_mismatches,
                @throughput_tps, @p50_ms, @p95_ms, @p99_ms, @race_delay_ms);
            """, conn);

        cmd.Parameters.AddWithValue("batch_id", batchId);
        cmd.Parameters.AddWithValue("source", source);
        cmd.Parameters.AddWithValue("mode", (short)o.Mode);
        cmd.Parameters.AddWithValue("lock_order", o.Mode == 2 ? o.LockOrder.ToString().ToLowerInvariant() : DBNull.Value);
        cmd.Parameters.AddWithValue("scenario", o.Scenario.Name);
        cmd.Parameters.AddWithValue("repeat_index", (short)result.RepeatIndex);
        cmd.Parameters.AddWithValue("seed", o.Seed);
        cmd.Parameters.AddWithValue("account_count", o.Scenario.AccountCount);
        cmd.Parameters.AddWithValue("transfer_count", o.TransferCount);
        cmd.Parameters.AddWithValue("concurrency", o.Concurrency);
        cmd.Parameters.AddWithValue("committed", r.Committed);
        cmd.Parameters.AddWithValue("rejected", r.Rejected);
        cmd.Parameters.AddWithValue("failed", r.Failed);
        cmd.Parameters.AddWithValue("retries", r.Retries);
        cmd.Parameters.AddWithValue("deadlocks", r.Deadlocks);
        cmd.Parameters.AddWithValue("serialization_failures", r.SerializationFailures);
        cmd.Parameters.AddWithValue("money_drift", v.MoneyDrift);
        cmd.Parameters.AddWithValue("negative_accounts", v.NegativeAccounts);
        cmd.Parameters.AddWithValue("ledger_mismatches", v.LedgerMismatches);
        cmd.Parameters.AddWithValue("throughput_tps", r.ThroughputTps);
        cmd.Parameters.AddWithValue("p50_ms", r.P50Ms);
        cmd.Parameters.AddWithValue("p95_ms", r.P95Ms);
        cmd.Parameters.AddWithValue("p99_ms", r.P99Ms);
        cmd.Parameters.AddWithValue("race_delay_ms", o.RaceDelayMs);

        await cmd.ExecuteNonQueryAsync();
    }

    public static async Task<IReadOnlyList<ModeSummary>> GetLatestBatchSummaryAsync(
        NpgsqlDataSource dataSource, string source = "cli")
    {
        await using var conn = await dataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            """
            WITH batches AS (
                SELECT batch_id, MAX(run_id) AS last_run_id, COUNT(DISTINCT mode) AS mode_count
                FROM benchmark_runs
                WHERE @source = '' OR source = @source
                GROUP BY batch_id
            ),
            latest AS (
                SELECT batch_id FROM batches
                ORDER BY (mode_count = 4) DESC, last_run_id DESC
                LIMIT 1
            )
            SELECT
                scenario,
                mode,
                COUNT(*)::int,
                COUNT(*) FILTER (WHERE money_drift = 0 AND negative_accounts = 0 AND ledger_mismatches = 0)::int,
                percentile_cont(0.5) WITHIN GROUP (ORDER BY ABS(money_drift)),
                percentile_cont(0.5) WITHIN GROUP (ORDER BY committed),
                percentile_cont(0.5) WITHIN GROUP (ORDER BY failed),
                percentile_cont(0.5) WITHIN GROUP (ORDER BY retries),
                percentile_cont(0.5) WITHIN GROUP (ORDER BY deadlocks),
                percentile_cont(0.5) WITHIN GROUP (ORDER BY throughput_tps),
                percentile_cont(0.5) WITHIN GROUP (ORDER BY committed * throughput_tps / transfer_count),
                percentile_cont(0.5) WITHIN GROUP (ORDER BY p99_ms)
            FROM benchmark_runs
            WHERE batch_id = (SELECT batch_id FROM latest) AND repeat_index > 0
            GROUP BY scenario, mode
            ORDER BY CASE scenario WHEN 'hot' THEN 0 ELSE 1 END, mode;
            """, conn);
        cmd.Parameters.AddWithValue("source", source);

        var summaries = new List<ModeSummary>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            summaries.Add(new ModeSummary(
                Scenario: reader.GetString(0),
                Mode: reader.GetInt16(1),
                Runs: reader.GetInt32(2),
                ConsistentRuns: reader.GetInt32(3),
                MedianAbsMoneyDrift: reader.GetDouble(4),
                MedianCommitted: reader.GetDouble(5),
                MedianFailed: reader.GetDouble(6),
                MedianRetries: reader.GetDouble(7),
                MedianDeadlocks: reader.GetDouble(8),
                MedianThroughputTps: reader.GetDouble(9),
                MedianCommittedTps: reader.GetDouble(10),
                MedianP99Ms: reader.GetDouble(11)));
        }

        return summaries;
    }

    public static async Task<IReadOnlyList<RunRow>> GetRecentRunsAsync(
        NpgsqlDataSource dataSource, string scenario = "", int limit = 50)
    {
        await using var conn = await dataSource.OpenConnectionAsync();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT run_id, batch_id::text, source, mode, scenario, repeat_index,
                   transfer_count, concurrency, committed, rejected, failed,
                   retries, deadlocks, serialization_failures,
                   money_drift, negative_accounts, ledger_mismatches,
                   throughput_tps, p50_ms, p95_ms, p99_ms,
                   to_char(executed_at, 'YYYY-MM-DD HH24:MI:SS')
            FROM benchmark_runs
            WHERE @scenario = '' OR scenario = @scenario
            ORDER BY run_id DESC
            LIMIT @limit;
            """, conn);
        cmd.Parameters.AddWithValue("scenario", scenario);
        cmd.Parameters.AddWithValue("limit", limit);

        var rows = new List<RunRow>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new RunRow(
                RunId: reader.GetInt32(0),
                BatchId: reader.GetString(1),
                Source: reader.GetString(2),
                Mode: reader.GetInt16(3),
                Scenario: reader.GetString(4),
                RepeatIndex: reader.GetInt16(5),
                TransferCount: reader.GetInt32(6),
                Concurrency: reader.GetInt32(7),
                Committed: reader.GetInt32(8),
                Rejected: reader.GetInt32(9),
                Failed: reader.GetInt32(10),
                Retries: reader.GetInt32(11),
                Deadlocks: reader.GetInt32(12),
                SerializationFailures: reader.GetInt32(13),
                MoneyDrift: reader.GetInt64(14),
                NegativeAccounts: reader.GetInt32(15),
                LedgerMismatches: reader.GetInt32(16),
                ThroughputTps: reader.GetDouble(17),
                P50Ms: reader.GetDouble(18),
                P95Ms: reader.GetDouble(19),
                P99Ms: reader.GetDouble(20),
                ExecutedAt: reader.GetString(21)));
        }

        return rows;
    }
}

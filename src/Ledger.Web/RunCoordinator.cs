using Ledger.Core;
using Npgsql;

namespace Ledger.Web;

public record LastRunResult(
    int Mode,
    string Scenario,
    string StrategyName,
    int RepeatIndex,
    int Committed,
    int Rejected,
    int Failed,
    int Retries,
    int Deadlocks,
    int SerializationFailures,
    double ThroughputTps,
    double CommittedTps,
    double P99Ms,
    long MoneyDrift,
    int LedgerMismatches,
    bool IsConsistent)
{
    public static LastRunResult From(ExperimentResult r) => new(
        r.Options.Mode, r.Options.Scenario.Name, r.StrategyName, r.RepeatIndex,
        r.Run.Committed, r.Run.Rejected, r.Run.Failed, r.Run.Retries, r.Run.Deadlocks,
        r.Run.SerializationFailures, r.Run.ThroughputTps, r.Run.CommittedTps, r.Run.P99Ms,
        r.Verification.MoneyDrift, r.Verification.LedgerMismatches, r.Verification.IsConsistent);
}

public record RunStatus(
    bool Running,
    Guid? BatchId,
    int Step,
    int TotalSteps,
    int Mode,
    string Scenario,
    int RepeatIndex,
    int Completed,
    int Total,
    double CurrentTps,
    LastRunResult? LastResult,
    bool Cancelled,
    string? Error)
{
    public static readonly RunStatus Idle = new(false, null, 0, 0, 0, "", 0, 0, 0, 0, null, false, null);
}

public sealed class RunCoordinator(NpgsqlDataSource dataSource, ILogger<RunCoordinator> logger)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile RunStatus _status = RunStatus.Idle;
    private int _completed;
    private long _stepStartedTicks;
    private CancellationTokenSource? _cancellation;

    public bool IsRunning => _gate.CurrentCount == 0;

    public RunStatus GetStatus()
    {
        RunStatus status = _status;
        if (!status.Running)
        {
            return status;
        }

        int completed = Volatile.Read(ref _completed);
        double seconds = TimeSpan.FromTicks(DateTime.UtcNow.Ticks - Interlocked.Read(ref _stepStartedTicks)).TotalSeconds;
        double tps = seconds > 0 ? completed / seconds : 0;
        return status with { Completed = completed, CurrentTps = tps };
    }

    public bool TryStart(RunRequest request, out Guid batchId)
    {
        batchId = Guid.NewGuid();
        if (!_gate.Wait(0))
        {
            return false;
        }

        Guid id = batchId;
        var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        _ = Task.Run(() => ExecuteAsync(request, id, cancellation));
        return true;
    }

    public bool TryCancel()
    {
        CancellationTokenSource? cancellation = _cancellation;
        if (cancellation is null || !IsRunning)
        {
            return false;
        }

        try
        {
            cancellation.Cancel();
            return true;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    public async Task<bool> TryResetAsync(Scenario scenario)
    {
        if (!_gate.Wait(0))
        {
            return false;
        }

        try
        {
            await DbReset.ResetAsync(dataSource, scenario);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task ExecuteAsync(RunRequest request, Guid batchId, CancellationTokenSource cancellation)
    {
        CancellationToken token = cancellation.Token;
        try
        {
            var plan = request.BuildPlan();
            for (int i = 0; i < plan.Count; i++)
            {
                (ExperimentOptions options, int repeatIndex) = plan[i];

                Volatile.Write(ref _completed, 0);
                Interlocked.Exchange(ref _stepStartedTicks, DateTime.UtcNow.Ticks);
                _status = new RunStatus(
                    Running: true,
                    BatchId: batchId,
                    Step: i + 1,
                    TotalSteps: plan.Count,
                    Mode: options.Mode,
                    Scenario: options.Scenario.Name,
                    RepeatIndex: repeatIndex,
                    Completed: 0,
                    Total: options.TransferCount,
                    CurrentTps: 0,
                    LastResult: _status.LastResult,
                    Cancelled: false,
                    Error: null);

                ExperimentResult result = await ExperimentRunner.RunOnceAsync(
                    dataSource, options, batchId, repeatIndex, "web",
                    done => Volatile.Write(ref _completed, done),
                    token);

                _status = _status with { LastResult = LastRunResult.From(result) };
            }

            _status = _status with { Running = false, Completed = _status.Total };
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            logger.LogInformation("Benchmark run {BatchId} cancelled", batchId);
            _status = _status with { Running = false, Cancelled = true, Completed = Volatile.Read(ref _completed) };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Benchmark run failed");
            _status = _status with { Running = false, Error = ex.Message };
        }
        finally
        {
            _cancellation = null;
            cancellation.Dispose();
            _gate.Release();
        }
    }
}

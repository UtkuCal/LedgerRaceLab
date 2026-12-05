namespace Ledger.Core;

public record Transfer(int FromId, int ToId, long Amount);

public enum TransferOutcome
{
    Committed,
    Rejected,
    Failed
}

public readonly record struct TransferResult(
    TransferOutcome Outcome,
    int Retries = 0,
    int Deadlocks = 0,
    int SerializationFailures = 0,
    string? Error = null);
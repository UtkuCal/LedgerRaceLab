using Ledger.Core;

namespace Ledger.Tests;

public class WorkloadGeneratorTests
{
    [Fact]
    public void SameSeed_ProducesSameWorkload()
    {
        var first = WorkloadGenerator.Generate(1_000, 10, seed: 42);
        var second = WorkloadGenerator.Generate(1_000, 10, seed: 42);

        Assert.Equal(first, second);
    }

    [Fact]
    public void DifferentSeed_ProducesDifferentWorkload()
    {
        var first = WorkloadGenerator.Generate(1_000, 10, seed: 42);
        var second = WorkloadGenerator.Generate(1_000, 10, seed: 7);

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Transfers_AreValid()
    {
        var transfers = WorkloadGenerator.Generate(10_000, 10, seed: 42);

        Assert.All(transfers, t =>
        {
            Assert.NotEqual(t.FromId, t.ToId);
            Assert.InRange(t.FromId, 1, 10);
            Assert.InRange(t.ToId, 1, 10);
            Assert.InRange(t.Amount, WorkloadGenerator.MinAmount, WorkloadGenerator.MaxAmount);
        });
    }
}
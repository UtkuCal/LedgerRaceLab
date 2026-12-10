using Ledger.Web;

namespace Ledger.Tests;

public class RunRequestTests
{
    [Fact]
    public void Default_request_with_mode_is_valid()
    {
        Assert.Null(new RunRequest(Mode: 3).Validate());
    }

    [Fact]
    public void Missing_mode_is_rejected_unless_all()
    {
        Assert.NotNull(new RunRequest(Mode: null).Validate());
        Assert.Null(new RunRequest(Mode: null, All: true).Validate());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void Mode_outside_range_is_rejected_unless_all(int mode)
    {
        Assert.NotNull(new RunRequest(Mode: mode).Validate());
        Assert.Null(new RunRequest(Mode: mode, All: true).Validate());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(RunRequest.MaxConcurrency + 1)]
    public void Concurrency_outside_range_is_rejected(int concurrency)
    {
        Assert.NotNull(new RunRequest(Mode: 3, Concurrency: concurrency).Validate());
    }

    [Fact]
    public void Max_concurrency_stays_below_the_connection_pool_size()
    {
        Assert.True(RunRequest.MaxConcurrency < 64);
        Assert.Null(new RunRequest(Mode: 3, Concurrency: RunRequest.MaxConcurrency).Validate());
    }

    [Fact]
    public void Unknown_scenario_and_lock_order_are_rejected()
    {
        Assert.NotNull(new RunRequest(Mode: 1, Scenario: "warm").Validate());
        Assert.NotNull(new RunRequest(Mode: 2, LockOrder: "random").Validate());
    }

    [Fact]
    public void Naive_lock_order_is_capped()
    {
        Assert.Null(new RunRequest(Mode: 2, LockOrder: "naive", Transfers: RunRequest.MaxNaiveTransfers).Validate());
        Assert.NotNull(new RunRequest(Mode: 2, LockOrder: "naive", Transfers: RunRequest.MaxNaiveTransfers + 1).Validate());
        Assert.NotNull(new RunRequest(Mode: null, All: true, LockOrder: "naive", Transfers: 20_000).Validate());
        Assert.Null(new RunRequest(Mode: 3, LockOrder: "naive", Transfers: 20_000).Validate());
    }

    [Fact]
    public void Plan_for_single_mode_repeats_the_same_options()
    {
        var plan = new RunRequest(Mode: 4, Scenario: "cold", Repeat: 3).BuildPlan();

        Assert.Equal(3, plan.Count);
        Assert.All(plan, step => Assert.Equal(4, step.Options.Mode));
        Assert.All(plan, step => Assert.Equal("cold", step.Options.Scenario.Name));
        Assert.Equal(new[] { 1, 2, 3 }, plan.Select(step => step.RepeatIndex).ToArray());
    }

    [Fact]
    public void Plan_for_all_modes_runs_each_mode_in_order()
    {
        var plan = new RunRequest(Mode: null, All: true, Repeat: 2).BuildPlan();

        Assert.Equal(8, plan.Count);
        Assert.Equal(new[] { 1, 1, 2, 2, 3, 3, 4, 4 }, plan.Select(step => step.Options.Mode).ToArray());
    }
}

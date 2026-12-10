using System.Text.Json;
using System.Text.Json.Serialization;
using Ledger.Core;
using Ledger.Web;
using Microsoft.Extensions.Options;
using Npgsql;
using HttpJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(_ => Database.CreateDataSource());
builder.Services.AddSingleton<RunCoordinator>();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/health", async (NpgsqlDataSource dataSource, RunCoordinator coordinator) =>
{
    try
    {
        await using var conn = await dataSource.OpenConnectionAsync();
        return Results.Ok(new { database = "ok", running = coordinator.IsRunning });
    }
    catch (Exception ex)
    {
        return Results.Json(new { database = "error", error = ex.Message, running = coordinator.IsRunning },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.MapPost("/api/reset", async (ResetRequest request, RunCoordinator coordinator) =>
{
    Scenario scenario;
    try
    {
        scenario = Scenario.FromName(request.Scenario);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }

    return await coordinator.TryResetAsync(scenario)
        ? Results.Ok(new { scenario = scenario.Name })
        : Results.Conflict(new { error = "A run is already in progress." });
});

app.MapPost("/api/runs", (RunRequest request, RunCoordinator coordinator) =>
{
    string? error = request.Validate();
    if (error is not null)
    {
        return Results.BadRequest(new { error });
    }

    return coordinator.TryStart(request, out Guid batchId)
        ? Results.Accepted("/api/runs/live", new { batchId })
        : Results.Conflict(new { error = "A run is already in progress." });
});

app.MapPost("/api/runs/cancel", (RunCoordinator coordinator) =>
    coordinator.TryCancel()
        ? Results.Accepted("/api/runs/live", new { cancelling = true })
        : Results.Conflict(new { error = "No run is in progress." }));

app.MapGet("/api/runs/live", async (
    HttpContext context,
    RunCoordinator coordinator,
    IOptions<HttpJsonOptions> json,
    IHostApplicationLifetime lifetime) =>
{
    context.Response.Headers.ContentType = "text/event-stream";
    context.Response.Headers.CacheControl = "no-cache";

    using var stopping = CancellationTokenSource.CreateLinkedTokenSource(
        context.RequestAborted, lifetime.ApplicationStopping);
    CancellationToken token = stopping.Token;

    try
    {
        while (!token.IsCancellationRequested)
        {
            string payload = JsonSerializer.Serialize(coordinator.GetStatus(), json.Value.SerializerOptions);
            await context.Response.WriteAsync($"data: {payload}\n\n", token);
            await context.Response.Body.FlushAsync(token);
            await Task.Delay(250, token);
        }
    }
    catch (OperationCanceledException)
    {
    }
});

app.MapGet("/api/runs", async (NpgsqlDataSource dataSource, string? scenario, int? limit) =>
    Results.Ok(await ResultStore.GetRecentRunsAsync(dataSource, scenario ?? "", Math.Clamp(limit ?? 50, 1, 500))));

app.MapGet("/api/summary", async (NpgsqlDataSource dataSource, string? source) =>
    Results.Ok(await ResultStore.GetLatestBatchSummaryAsync(dataSource, source ?? "")));

app.MapGet("/api/accounts", async (NpgsqlDataSource dataSource, int? limit) =>
    Results.Ok(await AccountQueries.GetSnapshotAsync(dataSource, Math.Clamp(limit ?? 20, 1, 100))));

app.Run();

using System.Text.Json.Serialization;
using OurSpace.Profiles.Application;

namespace OurSpace.Profiles.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StartGenerationRequest(
    string? Prompt, Guid? BaseRevisionId, string? Mode, string? TemplateId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GenerationReportRequest(
    long? FencingToken, string? Outcome, bool Transient, string? Provider, string? Model, string? PromptVersion,
    int InputTokens, int OutputTokens, int LatencyMs, List<BuildDiagnostic>? Diagnostics,
    string? Authoring, SourceFilesRequest? Files, List<string>? Alternatives);

internal static class GenerationEndpoints
{
    private const int ReportRequestBytes = 256 * 1024;

    public static void MapCreatorGenerationEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/profiles/{profileId:guid}/generation-runs", async (Guid profileId, HttpContext context, GenerationOperations operations, CancellationToken cancellationToken) =>
        {
            var (request, error) = await BoundedJson.ReadAsync<StartGenerationRequest>(context, 16 * 1024);
            if (error is not null) return error;
            if (request!.Prompt is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["prompt"] = ["Required."] });
            var run = await operations.StartAsync(
                profileId, request.Prompt, request.BaseRevisionId, request.Mode ?? "document", request.TemplateId,
                cancellationToken);
            return run is null ? Results.NotFound() : Results.Accepted($"/api/v1/generation-runs/{run.Id}", run);
        });
        api.MapGet("/generation-runs/{runId:guid}", async (Guid runId, GenerationOperations operations, CancellationToken cancellationToken) =>
            await operations.GetAsync(runId, cancellationToken) is { } run ? Results.Ok(run) : Results.NotFound());
        api.MapPost("/generation-runs/{runId:guid}/cancellation", async (Guid runId, GenerationOperations operations, CancellationToken cancellationToken) =>
            await operations.CancelAsync(runId, cancellationToken) is { } run ? Results.Ok(run) : Results.NotFound());
    }

    public static void MapGenerationWorkerEndpoints(this RouteGroupBuilder worker)
    {
        worker.MapPost("/claim", async (HttpContext context, GenerationWorkerOperations operations, CancellationToken cancellationToken) =>
        {
            var (request, error) = await BoundedJson.ReadAsync<ClaimRequest>(context, 4 * 1024);
            if (error is not null) return error;
            var claim = await operations.ClaimAsync(request!.WorkerId ?? string.Empty, cancellationToken);
            return claim is null ? Results.NoContent() : Results.Ok(claim);
        });
        worker.MapPost("/{runId:guid}/heartbeat", async (Guid runId, HttpContext context, GenerationWorkerOperations operations, CancellationToken cancellationToken) =>
        {
            var (request, error) = await BoundedJson.ReadAsync<HeartbeatRequest>(context, 4 * 1024);
            if (error is not null) return error;
            if (request!.FencingToken is not { } fencing) return Results.ValidationProblem(new Dictionary<string, string[]> { ["fencingToken"] = ["Required."] });
            return Results.Ok(await operations.HeartbeatAsync(runId, fencing, cancellationToken));
        });
        worker.MapPost("/{runId:guid}/steps", async (Guid runId, HttpContext context, GenerationWorkerOperations operations, CancellationToken cancellationToken) =>
        {
            var (request, error) = await BoundedJson.ReadAsync<GenerationReportRequest>(context, ReportRequestBytes);
            if (error is not null) return error;
            var outcome = request!.Outcome switch
            {
                "candidate" => GenerationReportOutcome.Candidate,
                "invalid_output" => GenerationReportOutcome.InvalidOutput,
                "provider_error" => GenerationReportOutcome.ProviderError,
                _ => (GenerationReportOutcome?)null,
            };
            if (request.FencingToken is not { } fencing || outcome is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["report"] = ["fencingToken and outcome (candidate, invalid_output or provider_error) are required."] });
            }

            var run = await operations.ReportAsync(runId, new GenerationReport(fencing, outcome.Value, request.Transient,
                request.Provider ?? string.Empty, request.Model ?? string.Empty, request.PromptVersion ?? string.Empty,
                request.InputTokens, request.OutputTokens, request.LatencyMs, request.Diagnostics ?? [],
                request.Authoring, request.Files?.ProfileJson, request.Files?.ProfileTsx, request.Files?.StylesCss,
                request.Alternatives), cancellationToken);
            return Results.Ok(run);
        });
    }
}

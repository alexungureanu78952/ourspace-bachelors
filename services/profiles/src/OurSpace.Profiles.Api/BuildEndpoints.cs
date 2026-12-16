using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ClaimRequest(string? WorkerId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HeartbeatRequest(long? FencingToken);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CompletionRequest(long? FencingToken, string? Outcome, bool Transient, List<BuildDiagnostic>? Diagnostics, ArtifactRequest? Artifact);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ArtifactRequest(string? Html, Dictionary<string, string>? Headers, JsonElement Metadata);

public sealed class PreviewSettings
{
    /// <summary>Exact origin that serves /preview/{token}; it must not share cookies with the application origin.</summary>
    public string ContentOrigin { get; set; } = string.Empty;
}

internal static class BuildEndpoints
{
    public const string WorkerPolicy = "BuildWorker";
    public const string WorkerScope = "ourspace.worker";
    private const int CompletionRequestBytes = 3 * 1024 * 1024;

    public static void MapCreatorBuildEndpoints(this RouteGroupBuilder api)
    {
        api.MapPost("/profiles/{profileId:guid}/revisions/{revisionId:guid}/build-jobs", async (Guid profileId, Guid revisionId, BuildOperations operations, CancellationToken cancellationToken) =>
        {
            var job = await operations.ScheduleAsync(profileId, revisionId, cancellationToken);
            return job is null ? Results.NotFound() : Results.Accepted($"/api/v1/build-jobs/{job.Id}", job);
        });
        api.MapGet("/build-jobs/{jobId:guid}", async (Guid jobId, BuildOperations operations, CancellationToken cancellationToken) =>
            await operations.GetAsync(jobId, cancellationToken) is { } job ? Results.Ok(job) : Results.NotFound());
        api.MapPost("/build-jobs/{jobId:guid}/cancellation", async (Guid jobId, BuildOperations operations, CancellationToken cancellationToken) =>
            await operations.CancelAsync(jobId, cancellationToken) is { } job ? Results.Ok(job) : Results.NotFound());
        api.MapGet("/profiles/{profileId:guid}/page", async (Guid profileId, BuildOperations operations, IOptions<PreviewSettings> settings, CancellationToken cancellationToken) =>
        {
            var page = await operations.GetCurrentPageAsync(profileId, cancellationToken);
            return page is null
                ? Results.NotFound()
                : Results.Ok(new
                {
                    page.ArtifactId,
                    page.RevisionId,
                    page.BuiltAt,
                    url = settings.Value.ContentOrigin + "/preview/" + page.Token,
                    page.ExpiresAt,
                });
        });
        api.MapPost("/artifacts/{artifactId:guid}/preview-sessions", async (Guid artifactId, BuildOperations operations, IOptions<PreviewSettings> settings, CancellationToken cancellationToken) =>
        {
            var result = await operations.CreatePreviewAsync(artifactId, cancellationToken);
            if (result is null) return Results.NotFound();
            if (result.RenderJob is { } job)
            {
                return Results.Accepted($"/api/v1/build-jobs/{job.Id}", new { jobId = job.Id, status = "rendering" });
            }

            var session = result.Session!;
            return Results.Created((string?)null, new { url = settings.Value.ContentOrigin + "/preview/" + session.Token, session.ExpiresAt });
        });
    }

    public static void MapPreviewContent(this WebApplication app) =>
        app.MapGet("/preview/{token}", async (string token, HttpContext context, BuildOperations operations, CancellationToken cancellationToken) =>
        {
            var preview = await operations.OpenPreviewAsync(token, cancellationToken);
            if (preview is null) return Results.NotFound();
            foreach (var (name, value) in preview.Headers)
            {
                if (name != "Content-Type") context.Response.Headers[name] = value;
            }

            return Results.Content(preview.Html, preview.Headers["Content-Type"]);
        }).AllowAnonymous();

    public static void MapWorkerEndpoints(this RouteGroupBuilder worker)
    {
        worker.MapPost("/claim", async (
            HttpContext context, WorkerOperations operations, IOptions<PreviewSettings> settings,
            CancellationToken cancellationToken) =>
        {
            var (request, error) = await BoundedJson.ReadAsync<ClaimRequest>(context, 4 * 1024);
            if (error is not null) return error;
            var claim = await operations.ClaimAsync(
                request!.WorkerId ?? string.Empty, settings.Value.ContentOrigin, cancellationToken);
            return claim is null ? Results.NoContent() : Results.Ok(claim);
        });
        worker.MapPost("/{jobId:guid}/heartbeat", async (Guid jobId, HttpContext context, WorkerOperations operations, CancellationToken cancellationToken) =>
        {
            var (request, error) = await BoundedJson.ReadAsync<HeartbeatRequest>(context, 4 * 1024);
            if (error is not null) return error;
            if (request!.FencingToken is not { } fencing) return Results.ValidationProblem(new Dictionary<string, string[]> { ["fencingToken"] = ["Required."] });
            return Results.Ok(await operations.HeartbeatAsync(jobId, fencing, cancellationToken));
        });
        worker.MapPost("/{jobId:guid}/completion", async (Guid jobId, HttpContext context, WorkerOperations operations, CancellationToken cancellationToken) =>
        {
            var (request, error) = await BoundedJson.ReadAsync<CompletionRequest>(context, CompletionRequestBytes);
            if (error is not null) return error;
            if (request!.FencingToken is not { } fencing || !Enum.TryParse<BuildOutcome>(request.Outcome, true, out var outcome) ||
                request.Outcome is null || !Enum.GetNames<BuildOutcome>().Contains(request.Outcome, StringComparer.OrdinalIgnoreCase))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["completion"] = ["fencingToken and outcome (succeeded, rejected or failed) are required."] });
            }

            ArtifactSubmission? artifact = null;
            if (request.Artifact is { } submitted)
            {
                if (submitted.Html is null || submitted.Headers is null)
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["artifact"] = ["html, headers and metadata are required."] });
                }

                artifact = new ArtifactSubmission(submitted.Html, submitted.Headers, submitted.Metadata);
            }

            var job = await operations.CompleteAsync(jobId, new WorkerCompletion(fencing, outcome, request.Transient, request.Diagnostics ?? [], artifact), cancellationToken);
            return Results.Ok(job);
        });
    }
}

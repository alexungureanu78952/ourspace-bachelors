using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OurSpace.Hosting;
using OurSpace.Profiles.Api;
using OurSpace.Profiles.Api.Security;
using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;
using OurSpace.Profiles.Infrastructure;

if (await Deployment.TryHealthCheckAsync(args)) return;
var builder = WebApplication.CreateBuilder(args);
builder.AddDeploymentConfiguration();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ProfileExceptionHandler>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScoped<IProfileStore, EfProfileStore>();
builder.Services.AddScoped<IProfileDirectoryStore, EfProfileDirectoryStore>();
builder.Services.AddScoped<ProfileDirectoryOperations>();
builder.Services.AddScoped<ProfileOperations>();
builder.Services.AddScoped<ContentOperations>();
builder.Services.AddScoped<IRevisionStore, EfRevisionStore>();
builder.Services.AddScoped<RevisionOperations>();
builder.Services.AddScoped<IBuildStore, EfBuildStore>();
builder.Services.AddScoped<BuildOperations>();
builder.Services.AddScoped<WorkerOperations>();
builder.Services.AddScoped<IGenerationStore, EfGenerationStore>();
builder.Services.AddScoped<IPublicationStore, EfPublicationStore>();
builder.Services.AddScoped<IModerationStore, EfModerationStore>();
builder.Services.AddScoped<IArtifactRevocationStore, EfArtifactRevocationStore>();
builder.Services.AddScoped<IAvatarStore, EfAvatarStore>();
builder.Services.AddScoped<IArtifactRetentionStore, EfArtifactRetentionStore>();
builder.Services.AddScoped<ArtifactRenditionPlanner>();
builder.Services.AddScoped<IAccountStatusLookup, EfAccountStatusLookup>();
builder.Services.AddScoped<ProfilesAccountLifecycleHandler>();
builder.Services.AddScoped<PublicationOperations>();
builder.Services.AddScoped<PublicProfileOperations>();
builder.Services.AddScoped<ModerationOperations>();
builder.Services.AddScoped<ArtifactOperations>();
builder.Services.AddScoped<AvatarOperations>();
builder.Services.AddOptions<AvatarMaintenanceSettings>()
    .BindConfiguration("Avatars")
    .Validate(settings => settings.RetentionHours is >= 1 and <= 8760 &&
        settings.IntervalMinutes is >= 1 and <= 1440,
        "Avatars retention must be 1-8760 hours and the interval 1-1440 minutes.")
    .ValidateOnStart();
builder.Services.AddHostedService<AvatarGarbageCollector>();
builder.Services.AddOptions<ArtifactRetentionSettings>()
    .BindConfiguration("Retention")
    .Validate(settings => settings.PublishedVersionsToKeep is >= 1 and <= 500 &&
        settings.PublishedDays is >= 1 and <= 3650 &&
        settings.UnpublishedDays is >= 1 and <= 365 &&
        settings.AuditDays is >= 0 and <= 3650 &&
        settings.IntervalMinutes is >= 5 and <= 1440 &&
        settings.BatchSize is >= 1 and <= 5000,
        "Retention must keep 1-500 published versions, 1-3650 published days, 1-365 unpublished days, " +
        "0-3650 audit days, run every 5-1440 minutes and process 1-5000 rows per batch.")
    .ValidateOnStart();
builder.Services.AddHostedService<ArtifactRetentionService>();
builder.Services.AddScoped<GenerationOperations>();
builder.Services.AddScoped<GenerationWorkerOperations>();
var generationSettings = builder.Configuration.GetSection("Generation").Get<GenerationSettings>() ?? new GenerationSettings();
if (generationSettings.MaxModelCalls is < 1 or > 10 || generationSettings.MaxTokensPerRun is < 1000 or > 1_000_000 || generationSettings.MaxRunsPerOwnerPerDay < 1)
{
    throw new InvalidOperationException("Generation limits must be 1-10 model calls, 1000-1000000 tokens and at least one run per day.");
}

builder.Services.AddSingleton(generationSettings);
builder.Services.AddOptions<PreviewSettings>()
    .BindConfiguration("Preview")
    .Validate(settings => Uri.TryCreate(settings.ContentOrigin, UriKind.Absolute, out var origin) &&
        origin.GetLeftPart(UriPartial.Authority) == settings.ContentOrigin && string.IsNullOrEmpty(origin.UserInfo) &&
        (origin.Scheme == Uri.UriSchemeHttps || builder.Environment.IsEnvironment("Testing")),
        "Preview:ContentOrigin must be an exact HTTPS origin separate from the application origin.")
    .ValidateOnStart();
builder.Services.AddDbContext<ProfilesDbContext>((services, options) =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    var connection = configuration.GetConnectionString("Profiles");
    if (string.IsNullOrWhiteSpace(connection))
    {
        throw new InvalidOperationException("ConnectionStrings:Profiles must be configured.");
    }

    options.UseNpgsql(connection);
});
builder.Services.AddOptions<AuthenticationSettings>()
    .BindConfiguration("Authentication")
    .Validate(settings => Uri.TryCreate(settings.Authority, UriKind.Absolute, out var authority) &&
        authority.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(authority.UserInfo),
        "Authentication:Authority must be an HTTPS issuer URL.")
    .Validate(settings => !string.IsNullOrWhiteSpace(settings.Audience), "Authentication:Audience is required.")
    .ValidateOnStart();
builder.Services.AddOptions<AccountEligibilitySettings>()
    .BindConfiguration("Eligibility")
    .Validate(settings => Uri.TryCreate(settings.Authority, UriKind.Absolute, out var authority) &&
        authority.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(authority.UserInfo),
        "Eligibility:Authority must be an HTTPS issuer URL.")
    .Validate(settings => settings.ClientId == ServiceAuthentication.ProfilesClientId,
        "Eligibility:ClientId must identify the Profiles service client.")
    .Validate(settings => settings.ClientSecret.Length >= 32,
        "Eligibility:ClientSecret must contain at least 32 characters.")
    .ValidateOnStart();
builder.Services.AddHttpClient("eligibility", client => client.Timeout = TimeSpan.FromSeconds(5))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<IAccountEligibilityTransport, AccountEligibilityTransport>();
builder.Services.AddScoped<IAccountEligibilityService, IdentityAccountEligibilityService>();
var requireBrokerTls = !builder.Environment.IsEnvironment("Testing");
builder.Services.AddOptions<BrokerSettings>().BindConfiguration("Broker")
    .Validate(settings => BrokerSettingsValidation.IsValid(settings, requireBrokerTls), BrokerSettingsValidation.Description)
    .ValidateOnStart();
builder.Services.AddSingleton<IAccountLifecycleQueueConsumer, RabbitMqAccountLifecycleQueueConsumer>();
builder.Services.AddHostedService<ProfilesAccountLifecycleConsumer>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<AuthenticationSettings>>((options, settings) =>
    {
        options.Authority = settings.Value.Authority;
        options.Audience = settings.Value.Audience;
        options.RequireHttpsMetadata = true;
        options.MapInboundClaims = false;
        options.TokenValidationParameters.ValidateIssuer = true;
        options.TokenValidationParameters.ValidateAudience = true;
        options.TokenValidationParameters.ValidateLifetime = true;
        options.TokenValidationParameters.RequireSignedTokens = true;
        options.TokenValidationParameters.ValidateIssuerSigningKey = true;
        options.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
    });
var workerClientId = builder.Configuration["Authentication:WorkerClientId"] is { Length: > 0 } configuredWorker
    ? configuredWorker
    : "ourspace-worker";
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser().Build())
    .AddPolicy("StableUser", policy => policy.RequireAuthenticatedUser().RequireAssertion(context =>
        Guid.TryParse(context.User.FindFirst("sub")?.Value, out var id) && id != Guid.Empty))
    // Client-credentials token of the build worker: its own scope and client, never a user subject.
    .AddPolicy(BuildEndpoints.WorkerPolicy, policy => policy.RequireAuthenticatedUser().RequireAssertion(context =>
    {
        var scopes = context.User.FindAll("scope").SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return scopes.Contains(BuildEndpoints.WorkerScope, StringComparer.Ordinal) &&
            context.User.FindFirst("client_id")?.Value == workerClientId &&
            !Guid.TryParse(context.User.FindFirst("sub")?.Value, out _);
    }));

var app = builder.Build();
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/health/live", () => Results.Ok(new { status = "alive" })).AllowAnonymous();
app.MapGet("/health/ready", async (ProfilesDbContext database, CancellationToken cancellationToken) =>
    await database.Database.CanConnectAsync(cancellationToken)
        ? Results.Ok(new { status = "ready" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable)).AllowAnonymous();

var profiles = app.MapGroup("/api/v1/profiles").RequireAuthorization("StableUser");
profiles.MapPost("/", async (CreateProfileRequest request, ProfileOperations operations, CancellationToken cancellationToken) =>
{
    if (request.DisplayName is null)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["displayName"] = ["Display name is required."] });
    }

    var profile = await operations.CreateAsync(
        request.DisplayName, request.Bio ?? string.Empty, request.Handle, cancellationToken);
    return Results.Created($"/api/v1/profiles/{profile.Id}", profile);
});
profiles.MapGet("/me", async (ProfileOperations operations, CancellationToken cancellationToken) =>
{
    var profile = await operations.GetMyAsync(cancellationToken);
    return profile is null ? Results.NotFound() : Results.Ok(profile);
});
profiles.MapPut("/me", async (UpdateProfileRequest request, ProfileOperations operations, CancellationToken cancellationToken) =>
{
    if (request.DisplayName is null)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["displayName"] = ["Display name is required."] });
    }

    var profile = await operations.UpdateMyAsync(
        request.DisplayName, request.Bio ?? string.Empty, request.Handle, cancellationToken);
    return profile is null ? Results.NotFound() : Results.Ok(profile);
});
profiles.MapPut("/me/handle", async (UpdateHandleRequest request, ProfileOperations operations, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Handle))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["handle"] = ["Username is required."] });
    }

    var profile = await operations.UpdateHandleAsync(request.Handle, cancellationToken);
    return profile is null ? Results.NotFound() : Results.Ok(profile);
});
profiles.MapGet("/{profileId:guid}", async (Guid profileId, ProfileOperations operations, CancellationToken cancellationToken) =>
{
    var profile = await operations.GetAsync(profileId, cancellationToken);
    return profile is null ? Results.NotFound() : Results.Ok(profile);
});
profiles.MapProfileDirectoryEndpoints();
profiles.MapGet("/{profileId:guid}/content", async (Guid profileId, HttpContext context, ContentOperations operations, CancellationToken cancellationToken) =>
{
    var content = await operations.GetAsync(profileId, cancellationToken);
    if (content is null) return Results.NotFound();
    context.Response.Headers.ETag = "\"" + content.Version.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\"";
    return Results.Ok(content);
});
profiles.MapPut("/{profileId:guid}/content", async (Guid profileId, HttpContext context, ContentOperations operations, CancellationToken cancellationToken) =>
{
    var ifMatch = context.Request.Headers.IfMatch.ToString();
    if (string.IsNullOrWhiteSpace(ifMatch)) return Results.StatusCode(StatusCodes.Status428PreconditionRequired);
    var version = ParseIfMatch(ifMatch);
    if (version is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["If-Match"] = ["If-Match must be a strong entity tag with a numeric version."] });
    var (content, error) = await BoundedJson.ReadAsync<ProfileContent>(context, BoundedJson.ContentRequestBytes);
    if (error is not null) return error;
    var normalized = content!.Normalize();
    normalized.Validate();
    var updated = await operations.UpdateAsync(profileId, version.Value, normalized, cancellationToken);
    if (updated is null) return Results.NotFound();
    context.Response.Headers.ETag = "\"" + updated.Version.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\"";
    return Results.Ok(updated);
});
profiles.MapPost("/{profileId:guid}/revisions", async (Guid profileId, HttpContext context, RevisionOperations operations, CancellationToken cancellationToken) =>
{
    var (request, error) = await BoundedJson.ReadAsync<CreateRevisionRequest>(context, BoundedJson.RevisionRequestBytes);
    if (error is not null) return error;
    var manifest = request!.Source?.Manifest;
    var files = request.Source?.Files;
    var missing = new Dictionary<string, string[]>();
    if (manifest?.SchemaVersion is null) missing["source.manifest.schemaVersion"] = ["Required."];
    if (manifest?.RuntimeVersion is null) missing["source.manifest.runtimeVersion"] = ["Required."];
    if (manifest?.PolicyVersion is null) missing["source.manifest.policyVersion"] = ["Required."];
    if (manifest?.EntryPoint is null) missing["source.manifest.entryPoint"] = ["Required."];
    var documentAuthoring = manifest?.SchemaVersion == SourceBundleV2.SchemaVersionV2 &&
        manifest.Authoring == SourceBundleV2.AuthoringDocument;
    if (manifest?.SchemaVersion == SourceBundleV2.SchemaVersionV2 && manifest.Authoring is null)
    {
        missing["source.manifest.authoring"] = ["Required for profile-source-v2."];
    }

    if (documentAuthoring)
    {
        if (files?.ProfileJson is null) missing["source.files.profile.json"] = ["Required."];
        if (files?.ProfileTsx is not null) missing["source.files.Profile.tsx"] = ["Not allowed in a document bundle."];
        if (files?.StylesCss is not null) missing["source.files.styles.css"] = ["Not allowed in a document bundle."];
    }
    else
    {
        if (files?.ProfileTsx is null) missing["source.files.Profile.tsx"] = ["Required."];
        if (files?.StylesCss is null) missing["source.files.styles.css"] = ["Required."];
        if (files?.ProfileJson is not null) missing["source.files.profile.json"] = ["Not allowed in a code bundle."];
    }

    if (missing.Count > 0) return Results.ValidationProblem(missing);

    RevisionResponse? revision;
    if (manifest!.SchemaVersion == SourceBundleV2.SchemaVersionV2)
    {
        var source = SourceBundleV2.Create(manifest.SchemaVersion!, manifest.RuntimeVersion!, manifest.PolicyVersion!, manifest.EntryPoint!,
            manifest.Authoring!, files!.ProfileJson ?? string.Empty, files.ProfileTsx ?? string.Empty, files.StylesCss ?? string.Empty);
        revision = await operations.CreateV2Async(profileId, request.ParentRevisionId, source, cancellationToken);
    }
    else
    {
        revision = await operations.CreateManualAsync(profileId, request.ParentRevisionId,
            new SourceManifestDto(manifest.SchemaVersion!, manifest.RuntimeVersion!, manifest.PolicyVersion!, manifest.EntryPoint!, SourceBundleV2.AuthoringCode),
            files!.ProfileTsx!, files.StylesCss!, cancellationToken);
    }

    return revision is null
        ? Results.NotFound()
        : Results.Created($"/api/v1/profiles/{profileId}/revisions/{revision.Id}", revision);
});
profiles.MapGet("/{profileId:guid}/revisions", async (Guid profileId, string? cursor, int? limit, RevisionOperations operations, CancellationToken cancellationToken) =>
{
    var page = await operations.ListAsync(profileId, cursor, limit, cancellationToken);
    return page is null ? Results.NotFound() : Results.Ok(page);
});
profiles.MapGet("/{profileId:guid}/revisions/{revisionId:guid}", async (Guid profileId, Guid revisionId, RevisionOperations operations, CancellationToken cancellationToken) =>
{
    var revision = await operations.GetAsync(profileId, revisionId, cancellationToken);
    return revision is null ? Results.NotFound() : Results.Ok(revision);
});
app.MapGroup("/api/v1").RequireAuthorization("StableUser").MapCreatorBuildEndpoints();
app.MapGroup("/internal/v1/build-jobs").RequireAuthorization(BuildEndpoints.WorkerPolicy).MapWorkerEndpoints();
app.MapGroup("/api/v1").RequireAuthorization("StableUser").MapCreatorGenerationEndpoints();
app.MapGroup("/api/v1").RequireAuthorization("StableUser").MapCreatorPublicationEndpoints();
app.MapGroup("/api/v1").RequireAuthorization("StableUser").MapCreatorModerationEndpoints();
app.MapGroup("/api/v1").RequireAuthorization("StableUser").MapArtifactEndpoints();
app.MapGroup("/api/v1").RequireAuthorization("StableUser").MapCreatorAvatarEndpoints();
app.MapGroup("/internal/v1/moderation-reviews").RequireAuthorization(BuildEndpoints.WorkerPolicy).MapModerationWorkerEndpoints();
app.MapGroup("/internal/v1/generation-runs").RequireAuthorization(BuildEndpoints.WorkerPolicy).MapGenerationWorkerEndpoints();
app.MapGroup("/internal/v1/avatar-jobs").RequireAuthorization(BuildEndpoints.WorkerPolicy).MapAvatarWorkerEndpoints();
app.MapPreviewContent();
app.MapAvatarContent();
app.MapPublicProfileApi();
app.MapPublicArtifact();
app.Run();

static int? ParseIfMatch(string value)
{
    var text = value.Trim();
    if (text.StartsWith("W/", StringComparison.Ordinal)) return null;
    if (text.Length >= 2 && text[0] == '"' && text[^1] == '"') text = text[1..^1];
    return int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var version) && version > 0
        ? version
        : null;
}

#pragma warning disable CA1050 // Top-level entry-point hook for the ASP.NET Core test host.
public partial class Program;
#pragma warning restore CA1050

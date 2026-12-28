using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OurSpace.Hosting;
using OurSpace.SocialGraph.Api;
using OurSpace.SocialGraph.Application;
using OurSpace.SocialGraph.Infrastructure;

if (await Deployment.TryHealthCheckAsync(args)) return;
var builder = WebApplication.CreateBuilder(args);
builder.AddDeploymentConfiguration();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GraphExceptionHandler>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScoped<IGraphStore, EfGraphStore>();
builder.Services.AddScoped<GraphOperations>();
builder.Services.AddScoped<GraphAuthorizationOperations>();
builder.Services.AddSingleton<IAccountEligibilityTransport, AccountEligibilityTransport>();
builder.Services.AddScoped<IIdentityAccountClient, IdentityAccountClient>();
builder.Services.AddOptions<AuthenticationSettings>()
    .BindConfiguration("Authentication")
    .Validate(settings => Uri.TryCreate(settings.Authority, UriKind.Absolute, out var authority) &&
        authority.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(authority.UserInfo),
        "Authentication:Authority must be an HTTPS issuer URL.")
    .Validate(settings => settings.Audience == ServiceAuthentication.SocialGraphScope,
        "Authentication:Audience must be ourspace.social-graph.")
    .ValidateOnStart();
builder.Services.AddOptions<AccountEligibilitySettings>()
    .BindConfiguration("Eligibility")
    .Validate(settings => Uri.TryCreate(settings.Authority, UriKind.Absolute, out var authority) &&
        authority.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(authority.UserInfo),
        "Eligibility:Authority must be an HTTPS issuer URL.")
    .Validate(settings => settings.ClientId == ServiceAuthentication.SocialGraphServiceClientId,
        "Eligibility:ClientId must identify the social-graph service client.")
    .Validate(settings => settings.ClientSecret.Length >= 32,
        "Eligibility:ClientSecret must contain at least 32 characters.")
    .ValidateOnStart();
var requireBrokerTls = !builder.Environment.IsEnvironment("Testing");
builder.Services.AddOptions<SocialGraphBrokerSettings>().BindConfiguration("Broker")
    .Validate(settings => BrokerSettingsValidation.IsValidConnection(settings, requireBrokerTls) &&
        !string.IsNullOrWhiteSpace(settings.Exchange), BrokerSettingsValidation.Description)
    .ValidateOnStart();
builder.Services.AddOptions<GraphOutboxDispatchSettings>().BindConfiguration("Outbox")
    .Validate(settings => settings.PollIntervalMilliseconds is >= 10 and <= 600000 && settings.BatchSize is >= 1 and <= 1000 &&
        settings.ProcessedRetentionDays is >= 0 and <= 3650 && settings.PruneIntervalMinutes is >= 1 and <= 1440,
        "Outbox poll interval must be 10-600000 ms, batch size 1-1000, processed retention 0-3650 days " +
        "and prune interval 1-1440 minutes.")
    .ValidateOnStart();
builder.Services.AddHttpClient("eligibility", client => client.Timeout = TimeSpan.FromSeconds(5))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<ISocialGraphEventPublisher, RabbitMqSocialGraphEventPublisher>();
builder.Services.AddScoped<GraphOutboxDispatcher>();
builder.Services.AddHostedService<GraphOutboxDispatcherService>();
builder.Services.AddScoped<GraphOutboxPruner>();
builder.Services.AddHostedService<GraphOutboxPrunerService>();
builder.Services.AddDbContext<SocialGraphDbContext>((services, options) =>
{
    var connection = services.GetRequiredService<IConfiguration>().GetConnectionString("SocialGraph");
    if (string.IsNullOrWhiteSpace(connection))
        throw new InvalidOperationException("ConnectionStrings:SocialGraph must be configured.");
    options.UseNpgsql(connection);
});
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
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser().Build())
    .AddPolicy("StableUser", policy => policy.RequireAuthenticatedUser().RequireAssertion(context =>
        Guid.TryParse(context.User.FindFirst("sub")?.Value, out var id) && id != Guid.Empty))
    .AddPolicy(ServiceAuthorizationPolicy.Name, policy => policy.RequireAuthenticatedUser().RequireAssertion(context =>
        ServiceAuthorizationPolicy.IsServiceClient(context.User)));

var app = builder.Build();
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/health/live", () => Results.Ok(new { status = "alive" })).AllowAnonymous();
app.MapGet("/health/ready", async (SocialGraphDbContext database, CancellationToken cancellationToken) =>
    await database.Database.CanConnectAsync(cancellationToken)
        ? Results.Ok(new { status = "ready" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable)).AllowAnonymous();

var graph = app.MapGroup("/api/v1/social-graph").RequireAuthorization("StableUser");
graph.MapPost("/friend-requests", async (
    SendFriendRequestRequest request, GraphOperations operations, CancellationToken cancellationToken) =>
{
    if (request.AddresseeId is not { } addresseeId || addresseeId == Guid.Empty)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["addresseeId"] = ["A target account ID is required."],
        });
    }

    return Results.Ok(await operations.SendFriendRequestAsync(addresseeId, cancellationToken));
});
graph.MapGet("/friend-requests/incoming", async (GraphOperations operations, CancellationToken cancellationToken) =>
    Results.Ok(await operations.ListIncomingRequestsAsync(cancellationToken)));
graph.MapGet("/friend-requests/outgoing", async (GraphOperations operations, CancellationToken cancellationToken) =>
    Results.Ok(await operations.ListOutgoingRequestsAsync(cancellationToken)));
graph.MapPost("/friend-requests/{requestId:guid}/accept", async (
    Guid requestId, GraphOperations operations, CancellationToken cancellationToken) =>
    Results.Ok(await operations.AcceptRequestAsync(requestId, cancellationToken)));
graph.MapPost("/friend-requests/{requestId:guid}/decline", async (
    Guid requestId, GraphOperations operations, CancellationToken cancellationToken) =>
    Results.Ok(await operations.DeclineRequestAsync(requestId, cancellationToken)));
graph.MapPost("/friend-requests/{requestId:guid}/cancel", async (
    Guid requestId, GraphOperations operations, CancellationToken cancellationToken) =>
    Results.Ok(await operations.CancelRequestAsync(requestId, cancellationToken)));
graph.MapGet("/friends", async (GraphOperations operations, CancellationToken cancellationToken) =>
    Results.Ok(await operations.ListFriendsAsync(cancellationToken)));
graph.MapDelete("/friends/{friendId:guid}", async (
    Guid friendId, GraphOperations operations, CancellationToken cancellationToken) =>
{
    await operations.RemoveFriendAsync(friendId, cancellationToken);
    return Results.NoContent();
});
graph.MapGet("/blocks", async (GraphOperations operations, CancellationToken cancellationToken) =>
    Results.Ok(await operations.ListBlocksAsync(cancellationToken)));
graph.MapPost("/blocks/{blockedId:guid}", async (
    Guid blockedId, GraphOperations operations, CancellationToken cancellationToken) =>
    Results.Ok(await operations.BlockUserAsync(blockedId, cancellationToken)));
graph.MapDelete("/blocks/{blockedId:guid}", async (
    Guid blockedId, GraphOperations operations, CancellationToken cancellationToken) =>
{
    await operations.UnblockUserAsync(blockedId, cancellationToken);
    return Results.NoContent();
});
graph.MapGet("/relationships/{otherId:guid}", async (
    Guid otherId, GraphOperations operations, CancellationToken cancellationToken) =>
    Results.Ok(await operations.GetRelationshipAsync(otherId, cancellationToken)));
graph.MapPost("/relationships/batch", async (
    RelationshipBatchRequest request, GraphOperations operations, CancellationToken cancellationToken) =>
{
    if (request.AccountIds is null)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["accountIds"] = ["accountIds is required."],
        });
    }

    if (request.AccountIds.Count > GraphOperations.MaxRelationshipBatchSize)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["accountIds"] = [$"At most {GraphOperations.MaxRelationshipBatchSize} account IDs can be queried at once."],
        });
    }

    if (request.AccountIds.Any(id => id == Guid.Empty))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["accountIds"] = ["Account IDs must be nonempty."],
        });
    }

    return Results.Ok(await operations.GetRelationshipsAsync(request.AccountIds, cancellationToken));
});

app.MapPost("/internal/v1/social-graph/authorization/relationships", async (
    RelationshipAuthorizationRequest request, GraphAuthorizationOperations operations, CancellationToken cancellationToken) =>
{
    if (request.ViewerId is not { } viewerId || viewerId == Guid.Empty)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["viewerId"] = ["A viewer account ID is required."],
        });
    }

    if (request.TargetIds is null)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["targetIds"] = ["targetIds is required."],
        });
    }

    if (request.TargetIds.Count > GraphAuthorizationOperations.MaxAuthorizationBatchSize)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["targetIds"] = [$"At most {GraphAuthorizationOperations.MaxAuthorizationBatchSize} target IDs can be evaluated at once."],
        });
    }

    if (request.TargetIds.Any(id => id == Guid.Empty))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["targetIds"] = ["Target account IDs must be nonempty."],
        });
    }

    return Results.Ok(await operations.EvaluateRelationshipsAsync(viewerId, request.TargetIds, cancellationToken));
}).RequireAuthorization(ServiceAuthorizationPolicy.Name);

if (args.Contains("--replay-outbox", StringComparer.Ordinal))
{
    await using var replayScope = app.Services.CreateAsyncScope();
    var replayDispatcher = replayScope.ServiceProvider.GetRequiredService<GraphOutboxDispatcher>();
    var replayed = await replayDispatcher.ReplayAllAsync(CancellationToken.None);
    Console.WriteLine($"Replayed {replayed} social-graph outbox event(s).");
    return;
}

app.Run();

#pragma warning disable CA1050 // Top-level entry-point hook for the ASP.NET Core test host.
public partial class Program;
#pragma warning restore CA1050

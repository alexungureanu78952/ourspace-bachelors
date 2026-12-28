using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OurSpace.Content.Api;
using OurSpace.Content.Application;
using OurSpace.Content.Infrastructure;
using OurSpace.Hosting;

if (await Deployment.TryHealthCheckAsync(args)) return;
var builder = WebApplication.CreateBuilder(args);
builder.AddDeploymentConfiguration();
// Media jobs carry base64 variants (bounded per kind); multipart-free upload endpoints and BoundedJson enforce
// tighter per-route limits before reading.
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 80 * 1024 * 1024);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ContentExceptionHandler>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScoped<IPostStore, EfPostStore>();
builder.Services.AddScoped<IMediaStore, EfMediaStore>();
builder.Services.AddScoped<PostOperations>();
builder.Services.AddScoped<MediaOperations>();
builder.Services.AddOptions<MediaMaintenanceSettings>().BindConfiguration("Media")
    .Validate(settings => settings.RetentionHours is >= 1 and <= 8760 && settings.IntervalMinutes is >= 1 and <= 1440,
        "Media retention must be 1-8760 hours and the interval 1-1440 minutes.")
    .ValidateOnStart();
builder.Services.AddHostedService<MediaGarbageCollector>();
builder.Services.AddSingleton<IAccountEligibilityTransport, AccountEligibilityTransport>();
builder.Services.AddScoped<IIdentityAccountClient, IdentityAccountClient>();
builder.Services.AddSingleton<ISocialGraphClient, SocialGraphAuthorizationClient>();
builder.Services.AddOptions<AuthenticationSettings>()
    .BindConfiguration("Authentication")
    .Validate(settings => Uri.TryCreate(settings.Authority, UriKind.Absolute, out var authority) &&
        authority.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(authority.UserInfo),
        "Authentication:Authority must be an HTTPS issuer URL.")
    .Validate(settings => settings.Audience == ServiceAuthentication.ContentScope,
        "Authentication:Audience must be ourspace.content.")
    .ValidateOnStart();
builder.Services.AddOptions<AccountEligibilitySettings>()
    .BindConfiguration("Eligibility")
    .Validate(settings => Uri.TryCreate(settings.Authority, UriKind.Absolute, out var authority) &&
        authority.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(authority.UserInfo),
        "Eligibility:Authority must be an HTTPS issuer URL.")
    .Validate(settings => settings.ClientId == ServiceAuthentication.ContentServiceClientId,
        "Eligibility:ClientId must identify the content service client.")
    .Validate(settings => settings.ClientSecret.Length >= 32,
        "Eligibility:ClientSecret must contain at least 32 characters.")
    .ValidateOnStart();
builder.Services.AddOptions<SocialGraphAuthorizationSettings>()
    .BindConfiguration("SocialGraph")
    .Validate(settings => Uri.TryCreate(settings.Authority, UriKind.Absolute, out var authority) &&
        authority.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(authority.UserInfo),
        "SocialGraph:Authority must be an HTTPS issuer URL.")
    .Validate(settings => Uri.TryCreate(settings.Origin, UriKind.Absolute, out var origin) &&
        origin.Scheme == Uri.UriSchemeHttps && origin.GetLeftPart(UriPartial.Authority) == settings.Origin &&
        string.IsNullOrEmpty(origin.UserInfo),
        "SocialGraph:Origin must be an exact HTTPS origin.")
    .Validate(settings => settings.ClientId == ServiceAuthentication.ContentServiceClientId,
        "SocialGraph:ClientId must identify the content service client.")
    .Validate(settings => settings.ClientSecret.Length >= 32,
        "SocialGraph:ClientSecret must contain at least 32 characters.")
    .ValidateOnStart();
var requireBrokerTls = !builder.Environment.IsEnvironment("Testing");
builder.Services.AddOptions<ContentBrokerSettings>().BindConfiguration("Broker")
    .Validate(settings => BrokerSettingsValidation.IsValidConnection(settings, requireBrokerTls) &&
        !string.IsNullOrWhiteSpace(settings.Exchange), BrokerSettingsValidation.Description)
    .ValidateOnStart();
builder.Services.AddOptions<ContentOutboxSettings>().BindConfiguration("Outbox")
    .Validate(settings => settings.PollIntervalMilliseconds is >= 10 and <= 600000 && settings.BatchSize is >= 1 and <= 1000 &&
        settings.ProcessedRetentionDays is >= 0 and <= 3650 && settings.PruneIntervalMinutes is >= 1 and <= 1440,
        "Outbox poll interval must be 10-600000 ms, batch size 1-1000, processed retention 0-3650 days " +
        "and prune interval 1-1440 minutes.")
    .ValidateOnStart();
builder.Services.AddHttpClient("eligibility", client => client.Timeout = TimeSpan.FromSeconds(5))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient("socialgraph", client => client.Timeout = TimeSpan.FromSeconds(5))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<IContentEventPublisher, RabbitMqContentEventPublisher>();
builder.Services.AddScoped<ContentOutboxDispatcher>();
builder.Services.AddHostedService<ContentOutboxDispatcherService>();
builder.Services.AddScoped<ContentOutboxPruner>();
builder.Services.AddHostedService<ContentOutboxPrunerService>();
builder.Services.AddDbContext<ContentDbContext>((services, options) =>
{
    var connection = services.GetRequiredService<IConfiguration>().GetConnectionString("Content");
    if (string.IsNullOrWhiteSpace(connection))
        throw new InvalidOperationException("ConnectionStrings:Content must be configured.");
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
    .AddPolicy(ContentServicePolicy.Name, policy => policy.RequireAuthenticatedUser().RequireAssertion(context =>
        ContentServicePolicy.IsServiceClient(context.User)))
    .AddPolicy(ContentWorkerPolicy.Name, policy => policy.RequireAuthenticatedUser().RequireAssertion(context =>
        ContentWorkerPolicy.IsWorker(context.User)));

var app = builder.Build();
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/health/live", () => Results.Ok(new { status = "alive" })).AllowAnonymous();
app.MapGet("/health/ready", async (ContentDbContext database, CancellationToken cancellationToken) =>
    await database.Database.CanConnectAsync(cancellationToken)
        ? Results.Ok(new { status = "ready" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable)).AllowAnonymous();

var content = app.MapGroup("/api/v1/content").RequireAuthorization("StableUser");
content.MapPostEndpoints();
content.MapMediaEndpoints();
app.MapGroup("/internal/v1/media-jobs").RequireAuthorization(ContentWorkerPolicy.Name).MapMediaWorkerEndpoints();

app.MapInternalContentEndpoints();
app.MapMediaContent();

if (args.Contains("--replay-outbox", StringComparer.Ordinal))
{
    await using var replayScope = app.Services.CreateAsyncScope();
    var replayDispatcher = replayScope.ServiceProvider.GetRequiredService<ContentOutboxDispatcher>();
    var replayed = await replayDispatcher.ReplayAllAsync(CancellationToken.None);
    Console.WriteLine($"Replayed {replayed} content outbox event(s).");
    return;
}

app.Run();

#pragma warning disable CA1050 // Top-level entry-point hook for the ASP.NET Core test host.
public partial class Program;
#pragma warning restore CA1050

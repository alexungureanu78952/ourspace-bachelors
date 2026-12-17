using System.Globalization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OurSpace.Bff.Api;
using OurSpace.Bff.Infrastructure;
using OurSpace.Hosting;

if (await Deployment.TryHealthCheckAsync(args)) return;
var builder = WebApplication.CreateBuilder(args);
builder.AddDeploymentConfiguration();
builder.AddPersistentKeys("OurSpace.Bff");
builder.Services.AddProblemDetails();
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
builder.Services.AddDataProtection().SetApplicationName("OurSpace.Bff");
builder.Services.AddOptions<BffSettings>().BindConfiguration("Bff")
    .Validate(settings => SecureOrigin(settings.Authority), "Bff:Authority must be an HTTPS origin.")
    .Validate(settings => SecureOrigin(settings.ProfilesOrigin), "Bff:ProfilesOrigin must be an HTTPS origin.")
    .Validate(settings => SecureOrigin(settings.SocialGraphOrigin), "Bff:SocialGraphOrigin must be an HTTPS origin.")
    .Validate(settings => SecureOrigin(settings.ContentOrigin), "Bff:ContentOrigin must be an HTTPS origin.")
    .Validate(settings => settings.ClientSecret.Length >= 32, "Bff:ClientSecret must contain at least 32 characters.").ValidateOnStart();
builder.Services.AddOptions<AccountEligibilitySettings>()
    .BindConfiguration("Eligibility")
    .Validate(settings => Uri.TryCreate(settings.Authority, UriKind.Absolute, out var authority) &&
        authority.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(authority.UserInfo),
        "Eligibility:Authority must be an HTTPS issuer URL.")
    .Validate(settings => settings.ClientId == ServiceAuthentication.BffClientId,
        "Eligibility:ClientId must identify the BFF service client.")
    .Validate(settings => settings.ClientSecret.Length >= 32,
        "Eligibility:ClientSecret must contain at least 32 characters.")
    .ValidateOnStart();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContextFactory<SessionDbContext>((services, options) =>
{
    options.UseNpgsql(services.GetRequiredService<IConfiguration>().GetConnectionString("Bff")
        ?? throw new InvalidOperationException("ConnectionStrings:Bff is required."));
});
builder.Services.AddSingleton<PostgresTicketStore>();
builder.Services.AddSingleton<ITicketStore>(services => services.GetRequiredService<PostgresTicketStore>());
builder.Services.AddScoped<BackendTokens>();
builder.Services.AddScoped<ProfilesBackend>();
builder.Services.AddScoped<SocialGraphBackend>();
builder.Services.AddScoped<BffAccountLifecycleHandler>();
builder.Services.AddHostedService<SessionMaintenance>();
builder.Services.AddHttpClient("identity", client => client.Timeout = TimeSpan.FromSeconds(10))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient("profiles", client => client.Timeout = TimeSpan.FromSeconds(10))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient("socialgraph", client => client.Timeout = TimeSpan.FromSeconds(10))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient("eligibility", client => client.Timeout = TimeSpan.FromSeconds(5))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<IAccountEligibilityTransport, AccountEligibilityTransport>();
builder.Services.AddScoped<IAccountEligibilityService, IdentityAccountEligibilityService>();
var requireBrokerTls = !builder.Environment.IsEnvironment("Testing");
builder.Services.AddOptions<BrokerSettings>().BindConfiguration("Broker")
    .Validate(settings => BrokerSettingsValidation.IsValid(settings, requireBrokerTls), BrokerSettingsValidation.Description)
    .ValidateOnStart();
builder.Services.AddSingleton<IAccountLifecycleQueueConsumer, RabbitMqAccountLifecycleQueueConsumer>();
builder.Services.AddHostedService<BffAccountLifecycleConsumer>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "__Host-OurSpace.Bff";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
        options.SlidingExpiration = false;
        options.Events.OnRedirectToLogin = context => { context.Response.StatusCode = 401; return Task.CompletedTask; };
        options.Events.OnRedirectToAccessDenied = context => { context.Response.StatusCode = 403; return Task.CompletedTask; };
    }).AddOpenIdConnect();
builder.Services.AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
    .Configure<ITicketStore>((options, store) => options.SessionStore = store);
builder.Services.AddOptions<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme)
    .Configure<IOptions<BffSettings>>((options, settings) =>
    {
        options.Authority = settings.Value.Authority;
        options.ClientId = "ourspace-bff";
        options.ClientSecret = settings.Value.ClientSecret;
        options.ResponseType = "code";
        options.ResponseMode = "query";
        options.UsePkce = true;
        options.RequireHttpsMetadata = true;
        options.BackchannelHttpHandler = new SocketsHttpHandler { AllowAutoRedirect = false };
        options.TokenValidationParameters.NameClaimType = "name";
        options.SaveTokens = true;
        options.MapInboundClaims = false;
        options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.UseTokenLifetime = false;
        options.GetClaimsFromUserInfoEndpoint = false;
        options.Scope.Clear();
        options.Scope.Add("openid");
        options.Scope.Add("profile");
        options.Scope.Add("offline_access");
        options.Scope.Add("ourspace.profiles");
        options.Scope.Add(ServiceAuthentication.SocialGraphScope);
        options.Events.OnRedirectToIdentityProvider = context =>
        {
            // AuthenticationProperties.Parameters are not forwarded to the OIDC redirect
            // automatically — copy ui_locales into the protocol message so Identity sees it.
            if (context.Properties.Parameters.TryGetValue("ui_locales", out var locale) && locale is string { Length: > 0 } localeStr)
                context.ProtocolMessage.SetParameter("ui_locales", localeStr);
            return Task.CompletedTask;
        };
        options.Events.OnTicketReceived = context =>
        {
            context.Properties!.ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(30);
            context.Properties!.AllowRefresh = false;
            return Task.CompletedTask;
        };
        options.Events.OnRemoteFailure = context =>
        {
            context.HandleResponse();
            context.Response.StatusCode = 400;
            return context.Response.WriteAsync("Authentication could not be completed.");
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = "__Host-OurSpace.Bff.Csrf";
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
});
var app = builder.Build();
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    var bffSettings = context.RequestServices.GetRequiredService<IOptions<BffSettings>>().Value;
    context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; connect-src 'self'; img-src 'self' data:; font-src 'self'; frame-src " + bffSettings.ContentOrigin + "; form-action 'self' " + bffSettings.Authority + "; frame-ancestors 'none'; base-uri 'none'";
    await next(context);
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.MapGet("/health/ready", async (SessionDbContext database, CancellationToken cancellationToken) =>
    await database.Database.CanConnectAsync(cancellationToken) ? Results.Ok(new { status = "ready" }) : Results.StatusCode(503));
app.MapGet("/health/live", () => Results.Ok(new { status = "alive" }));
app.MapGet("/bff/account/delete", (string? locale, IOptions<BffSettings> settings) =>
{
    var target = settings.Value.Authority.TrimEnd('/') + "/account/delete";
    if (locale is "en" or "ro") target += "?locale=" + locale;
    return Results.Redirect(target, permanent: false);
});
app.MapGet("/bff/login", (string? returnUrl, HttpContext context) =>
{
    var props = new AuthenticationProperties { RedirectUri = LocalPath(returnUrl) ? returnUrl : "/" };
    if (context.Request.Cookies.TryGetValue("locale", out var locale) && locale == "ro")
        props.Parameters["ui_locales"] = "ro";
    return Results.Challenge(props, [OpenIdConnectDefaults.AuthenticationScheme]);
});
app.MapGet("/bff/public/profiles/{handle}", async (string handle, ProfilesBackend profiles, CancellationToken cancellationToken) =>
    await Forward(await profiles.GetPublicProfileAsync(handle, cancellationToken), cancellationToken)).AllowAnonymous();
app.MapGet("/bff/assets/{assetId:guid}", async (
    Guid assetId, ProfilesBackend profiles, CancellationToken cancellationToken) =>
{
    using var response = await profiles.GetAssetAsync(assetId, cancellationToken);
    if (!response.IsSuccessStatusCode) return Results.NotFound();
    var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
    return Results.Bytes(bytes, response.Content.Headers.ContentType?.MediaType ?? "image/webp");
}).AllowAnonymous();
var api = app.MapGroup("/bff").RequireAuthorization();
api.AddEndpointFilter(async (context, next) =>
{
    var path = context.HttpContext.Request.Path;
    if (path.Equals("/bff/csrf", StringComparison.OrdinalIgnoreCase) ||
        path.Equals("/bff/logout", StringComparison.OrdinalIgnoreCase))
    {
        return await next(context);
    }

    var user = context.HttpContext.User;
    var userIdValue = user.FindFirst("sub")?.Value;
    var versionValue = user.FindFirst(ServiceAuthentication.AccountVersionClaim)?.Value;
    if (!Guid.TryParse(userIdValue, out var userId) || userId == Guid.Empty ||
        !long.TryParse(versionValue, NumberStyles.None, CultureInfo.InvariantCulture, out var accountVersion) ||
        accountVersion < 1)
    {
        await RemoveBffSessionAsync(context.HttpContext);
        return Results.Unauthorized();
    }

    var eligibility = context.HttpContext.RequestServices.GetRequiredService<IAccountEligibilityService>();
    var outcome = await eligibility.CheckAsync(userId, accountVersion, context.HttpContext.RequestAborted);
    if (outcome == AccountEligibilityOutcome.Unavailable)
    {
        // Keep the otherwise-valid session; a transient authority outage must not sign the account out.
        return Results.Problem(
            statusCode: StatusCodes.Status503ServiceUnavailable,
            title: "Account eligibility unavailable",
            detail: "Account eligibility could not be verified. Try again shortly.");
    }

    if (outcome != AccountEligibilityOutcome.Eligible)
    {
        await RemoveBffSessionAsync(context.HttpContext);
        return Results.Unauthorized();
    }

    return await next(context);
});
api.AddEndpointFilter(async (context, next) =>
{
    if (!HttpMethods.IsGet(context.HttpContext.Request.Method))
    {
        try { await context.HttpContext.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(context.HttpContext); }
        catch (AntiforgeryValidationException) { return Results.BadRequest(new { error = "Invalid CSRF token." }); }
    }
    return await next(context);
});
api.MapGet("/me", (HttpContext context) => Results.Ok(new
{
    userId = context.User.FindFirst("sub")?.Value,
    name = context.User.FindFirst("name")?.Value,
}));
api.MapGet("/csrf", (HttpContext context, IAntiforgery antiforgery) => Results.Ok(new { token = antiforgery.GetAndStoreTokens(context).RequestToken }));
api.MapPost("/logout", () => Results.SignOut(new AuthenticationProperties { RedirectUri = "/" },
    [CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme]));
api.MapPost("/profiles", async (CreateProfileRequest input, HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.CreateAsync(context, input), context.RequestAborted));
api.MapGet("/profiles/me", async (HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.GetMyAsync(context), context.RequestAborted));
api.MapPut("/profiles/me", async (UpdateProfileRequest input, HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.UpdateMyAsync(context, input), context.RequestAborted));
api.MapPut("/profiles/me/handle", async (HttpContext context, ProfilesBackend profiles) =>
{
    const int maxBytes = 2 * 1024;
    if (!context.Request.HasJsonContentType()) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
    if (context.Request.ContentLength > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
    using var buffer = new MemoryStream();
    var chunk = new byte[512];
    int read;
    while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
    {
        if (buffer.Length + read > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        buffer.Write(chunk, 0, read);
    }

    return await Forward(await profiles.SendJsonAsync(context, HttpMethod.Put, "/api/v1/profiles/me/handle", buffer.ToArray()), context.RequestAborted);
});
api.MapGet("/profiles/{id:guid}", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.GetAsync(context, id), context.RequestAborted));
api.MapGet("/profiles/search", async (string? q, HttpContext context, ProfilesBackend profiles) =>
{
    if (q is { Length: > 100 })
    {
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["q"] = ["Search query must be at most 100 characters."],
        });
    }

    return await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get,
        "/api/v1/profiles/search?q=" + Uri.EscapeDataString(q ?? string.Empty)), context.RequestAborted);
});
api.MapPost("/profiles/summaries", async (HttpContext context, ProfilesBackend profiles) =>
{
    var (body, error) = await ReadBoundedJsonAsync(context, 16 * 1024, context.RequestAborted);
    if (error is not null) return error;
    return await Forward(await profiles.SendJsonAsync(context, HttpMethod.Post,
        "/api/v1/profiles/summaries", body!), context.RequestAborted);
});
api.MapGet("/profiles/{id:guid}/publication", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get, $"/api/v1/profiles/{id}/publication"), context.RequestAborted));
api.MapGet("/profiles/{id:guid}/publication/history", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get, $"/api/v1/profiles/{id}/publication/history"), context.RequestAborted));
api.MapGet("/profiles/{id:guid}/publication/validation", async (Guid id, Guid? artifactId, HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get,
        $"/api/v1/profiles/{id}/publication/validation{(artifactId is { } value ? "?artifactId=" + value : string.Empty)}"), context.RequestAborted));
api.MapPut("/profiles/{id:guid}/publication", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
{
    const int maxBytes = 4 * 1024;
    if (!context.Request.HasJsonContentType()) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
    if (context.Request.ContentLength > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
    using var buffer = new MemoryStream();
    var chunk = new byte[1024];
    int read;
    while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
    {
        if (buffer.Length + read > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        buffer.Write(chunk, 0, read);
    }

    return await Forward(await profiles.SendJsonAsync(context, HttpMethod.Put, $"/api/v1/profiles/{id}/publication", buffer.ToArray()), context.RequestAborted);
});
api.MapPost("/profiles/{id:guid}/publication/restore", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
{
    const int maxBytes = 4 * 1024;
    if (!context.Request.HasJsonContentType()) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
    if (context.Request.ContentLength > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
    using var buffer = new MemoryStream();
    var chunk = new byte[1024];
    int read;
    while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
    {
        if (buffer.Length + read > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        buffer.Write(chunk, 0, read);
    }

    return await Forward(await profiles.SendJsonAsync(context, HttpMethod.Post, $"/api/v1/profiles/{id}/publication/restore", buffer.ToArray()), context.RequestAborted);
});
api.MapGet("/profiles/{id:guid}/page", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get, $"/api/v1/profiles/{id}/page"), context.RequestAborted));
api.MapGet("/profiles/{id:guid}/content", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get, $"/api/v1/profiles/{id}/content"), context.RequestAborted));
api.MapPut("/profiles/{id:guid}/content", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
{
    const int maxBytes = 128 * 1024; // Same bound as the Profiles API.
    if (!context.Request.HasJsonContentType()) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
    if (context.Request.ContentLength > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
    using var buffer = new MemoryStream();
    var chunk = new byte[16 * 1024];
    int read;
    while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
    {
        if (buffer.Length + read > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        buffer.Write(chunk, 0, read);
    }

    return await Forward(await profiles.SendJsonAsync(context, HttpMethod.Put, $"/api/v1/profiles/{id}/content", buffer.ToArray()), context.RequestAborted);
});
api.MapPost("/profiles/{id:guid}/revisions", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
{
    const int maxBytes = 128 * 1024; // Same bound as the Profiles API; rejects oversize bodies before forwarding.
    if (!context.Request.HasJsonContentType()) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
    if (context.Request.ContentLength > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
    using var buffer = new MemoryStream();
    var chunk = new byte[16 * 1024];
    int read;
    while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
    {
        if (buffer.Length + read > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        buffer.Write(chunk, 0, read);
    }

    return await Forward(await profiles.CreateRevisionAsync(context, id, buffer.ToArray()), context.RequestAborted);
});
api.MapGet("/profiles/{id:guid}/revisions", async (Guid id, string? cursor, int? limit, HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.ListRevisionsAsync(context, id, cursor, limit), context.RequestAborted));
api.MapGet("/profiles/{id:guid}/revisions/{revisionId:guid}", async (Guid id, Guid revisionId, HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.GetRevisionAsync(context, id, revisionId), context.RequestAborted));
api.MapPost("/profiles/{id:guid}/revisions/{revisionId:guid}/build-jobs", async (Guid id, Guid revisionId, HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Post, $"/api/v1/profiles/{id}/revisions/{revisionId}/build-jobs"), context.RequestAborted));
api.MapGet("/build-jobs/{jobId:guid}", async (Guid jobId, HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get, $"/api/v1/build-jobs/{jobId}"), context.RequestAborted));
api.MapPost("/build-jobs/{jobId:guid}/cancellation", async (Guid jobId, HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Post, $"/api/v1/build-jobs/{jobId}/cancellation"), context.RequestAborted));
api.MapPost("/profiles/{id:guid}/generation-runs", async (Guid id, HttpContext context, ProfilesBackend profiles) =>
{
    const int maxBytes = 16 * 1024;
    if (!context.Request.HasJsonContentType()) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
    if (context.Request.ContentLength > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
    using var buffer = new MemoryStream();
    var chunk = new byte[4 * 1024];
    int read;
    while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
    {
        if (buffer.Length + read > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        buffer.Write(chunk, 0, read);
    }

    return await Forward(await profiles.SendJsonAsync(context, HttpMethod.Post, $"/api/v1/profiles/{id}/generation-runs", buffer.ToArray()), context.RequestAborted);
});
api.MapGet("/generation-runs/{runId:guid}", async (Guid runId, HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get, $"/api/v1/generation-runs/{runId}"), context.RequestAborted));
api.MapPost("/generation-runs/{runId:guid}/cancellation", async (Guid runId, HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Post, $"/api/v1/generation-runs/{runId}/cancellation"), context.RequestAborted));
api.MapGet("/moderation/access", async (HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get, "/api/v1/moderation/access"), context.RequestAborted));
api.MapGet("/moderation/reviews", async (HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get, "/api/v1/moderation/reviews"), context.RequestAborted));
api.MapGet("/moderation/reviews/{reviewId:guid}", async (Guid reviewId, HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get, $"/api/v1/moderation/reviews/{reviewId}"), context.RequestAborted));
api.MapPost("/moderation/reviews/{reviewId:guid}/appeal", async (Guid reviewId, HttpContext context, ProfilesBackend profiles) =>
{
    const int maxBytes = 8 * 1024;
    if (!context.Request.HasJsonContentType()) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
    if (context.Request.ContentLength > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
    using var buffer = new MemoryStream();
    var chunk = new byte[1024];
    int read;
    while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
    {
        if (buffer.Length + read > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        buffer.Write(chunk, 0, read);
    }

    return await Forward(await profiles.SendJsonAsync(context, HttpMethod.Post,
        $"/api/v1/moderation/reviews/{reviewId}/appeal", buffer.ToArray()), context.RequestAborted);
});
api.MapPost("/moderation/reviews/{reviewId:guid}/decision", async (Guid reviewId, HttpContext context, ProfilesBackend profiles) =>
{
    const int maxBytes = 8 * 1024;
    if (!context.Request.HasJsonContentType()) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
    if (context.Request.ContentLength > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
    using var buffer = new MemoryStream();
    var chunk = new byte[1024];
    int read;
    while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
    {
        if (buffer.Length + read > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        buffer.Write(chunk, 0, read);
    }

    return await Forward(await profiles.SendJsonAsync(context, HttpMethod.Post,
        $"/api/v1/moderation/reviews/{reviewId}/decision", buffer.ToArray()), context.RequestAborted);
});
api.MapPost("/profiles/{profileId:guid}/avatar", async (Guid profileId, HttpContext context, ProfilesBackend profiles) =>
{
    const int maxBytes = 5 * 1024 * 1024;
    if (context.Request.ContentLength > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
    using var buffer = new MemoryStream();
    var chunk = new byte[81920];
    int read;
    while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
    {
        if (buffer.Length + read > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        buffer.Write(chunk, 0, read);
    }

    if (buffer.Length == 0) return Results.BadRequest(new { error = "An image is required." });
    // The asset worker detects the format from bytes; the request MIME type is never trusted.
    return await Forward(await profiles.SendBytesAsync(context, HttpMethod.Post,
        $"/api/v1/profiles/{profileId}/avatar", buffer.ToArray(), "application/octet-stream"),
        context.RequestAborted);
});
api.MapGet("/profiles/{profileId:guid}/avatar-jobs/{jobId:guid}", async (
    Guid profileId, Guid jobId, HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Get,
        $"/api/v1/profiles/{profileId}/avatar-jobs/{jobId}"), context.RequestAborted));
api.MapPost("/artifacts/{artifactId:guid}/revocation", async (Guid artifactId, HttpContext context, ProfilesBackend profiles) =>
{
    const int maxBytes = 8 * 1024;
    if (!context.Request.HasJsonContentType()) return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
    if (context.Request.ContentLength > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
    using var buffer = new MemoryStream();
    var chunk = new byte[1024];
    int read;
    while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
    {
        if (buffer.Length + read > maxBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        buffer.Write(chunk, 0, read);
    }

    return await Forward(await profiles.SendJsonAsync(context, HttpMethod.Post,
        $"/api/v1/artifacts/{artifactId}/revocation", buffer.ToArray()), context.RequestAborted);
});
api.MapPost("/artifacts/{artifactId:guid}/preview-sessions", async (Guid artifactId, HttpContext context, ProfilesBackend profiles) =>
    await Forward(await profiles.SendBodylessAsync(context, HttpMethod.Post, $"/api/v1/artifacts/{artifactId}/preview-sessions"), context.RequestAborted));

api.MapGet("/social-graph/friend-requests/incoming", async (HttpContext context, SocialGraphBackend graph) =>
    await Forward(await graph.SendBodylessAsync(context, HttpMethod.Get, "/api/v1/social-graph/friend-requests/incoming"), context.RequestAborted));
api.MapGet("/social-graph/friend-requests/outgoing", async (HttpContext context, SocialGraphBackend graph) =>
    await Forward(await graph.SendBodylessAsync(context, HttpMethod.Get, "/api/v1/social-graph/friend-requests/outgoing"), context.RequestAborted));
api.MapPost("/social-graph/friend-requests", async (HttpContext context, SocialGraphBackend graph) =>
{
    var (body, error) = await ReadBoundedJsonAsync(context, 2 * 1024, context.RequestAborted);
    if (error is not null) return error;
    return await Forward(await graph.SendJsonAsync(context, HttpMethod.Post,
        "/api/v1/social-graph/friend-requests", body!), context.RequestAborted);
});
api.MapPost("/social-graph/friend-requests/{requestId:guid}/accept", async (Guid requestId, HttpContext context, SocialGraphBackend graph) =>
    await Forward(await graph.SendBodylessAsync(context, HttpMethod.Post, $"/api/v1/social-graph/friend-requests/{requestId}/accept"), context.RequestAborted));
api.MapPost("/social-graph/friend-requests/{requestId:guid}/decline", async (Guid requestId, HttpContext context, SocialGraphBackend graph) =>
    await Forward(await graph.SendBodylessAsync(context, HttpMethod.Post, $"/api/v1/social-graph/friend-requests/{requestId}/decline"), context.RequestAborted));
api.MapPost("/social-graph/friend-requests/{requestId:guid}/cancel", async (Guid requestId, HttpContext context, SocialGraphBackend graph) =>
    await Forward(await graph.SendBodylessAsync(context, HttpMethod.Post, $"/api/v1/social-graph/friend-requests/{requestId}/cancel"), context.RequestAborted));
api.MapGet("/social-graph/friends", async (HttpContext context, SocialGraphBackend graph) =>
    await Forward(await graph.SendBodylessAsync(context, HttpMethod.Get, "/api/v1/social-graph/friends"), context.RequestAborted));
api.MapDelete("/social-graph/friends/{friendId:guid}", async (Guid friendId, HttpContext context, SocialGraphBackend graph) =>
    await Forward(await graph.SendBodylessAsync(context, HttpMethod.Delete, $"/api/v1/social-graph/friends/{friendId}"), context.RequestAborted));
api.MapGet("/social-graph/blocks", async (HttpContext context, SocialGraphBackend graph) =>
    await Forward(await graph.SendBodylessAsync(context, HttpMethod.Get, "/api/v1/social-graph/blocks"), context.RequestAborted));
api.MapPost("/social-graph/blocks/{blockedId:guid}", async (Guid blockedId, HttpContext context, SocialGraphBackend graph) =>
    await Forward(await graph.SendBodylessAsync(context, HttpMethod.Post, $"/api/v1/social-graph/blocks/{blockedId}"), context.RequestAborted));
api.MapDelete("/social-graph/blocks/{blockedId:guid}", async (Guid blockedId, HttpContext context, SocialGraphBackend graph) =>
    await Forward(await graph.SendBodylessAsync(context, HttpMethod.Delete, $"/api/v1/social-graph/blocks/{blockedId}"), context.RequestAborted));
api.MapGet("/social-graph/relationships/{otherId:guid}", async (Guid otherId, HttpContext context, SocialGraphBackend graph) =>
    await Forward(await graph.SendBodylessAsync(context, HttpMethod.Get, $"/api/v1/social-graph/relationships/{otherId}"), context.RequestAborted));
api.MapPost("/social-graph/relationships/batch", async (HttpContext context, SocialGraphBackend graph) =>
{
    var (body, error) = await ReadBoundedJsonAsync(context, 16 * 1024, context.RequestAborted);
    if (error is not null) return error;
    return await Forward(await graph.SendJsonAsync(context, HttpMethod.Post,
        "/api/v1/social-graph/relationships/batch", body!), context.RequestAborted);
});
var webRoot = app.Environment.WebRootPath ?? string.Empty;
app.MapFallback(async (HttpContext ctx) =>
{
    // Next.js static export generates flat files: profile.html, create.html, edit.html.
    // Serve the route-specific HTML so React hydrates with matching pre-rendered content.
    var segment = ctx.Request.Path.Value?.TrimStart('/').Split('/')[0] ?? string.Empty;
    var routeHtml = !string.IsNullOrEmpty(segment) ? Path.Combine(webRoot, segment + ".html") : null;
    var filePath = routeHtml != null && File.Exists(routeHtml) ? routeHtml : Path.Combine(webRoot, "index.html");
    ctx.Response.ContentType = "text/html; charset=utf-8";
    await ctx.Response.SendFileAsync(filePath);
}).AllowAnonymous();
app.Run();

static async Task<(byte[]? Body, IResult? Error)> ReadBoundedJsonAsync(
    HttpContext context, int maxBytes, CancellationToken cancellationToken)
{
    if (!context.Request.HasJsonContentType()) return (null, Results.StatusCode(StatusCodes.Status415UnsupportedMediaType));
    if (context.Request.ContentLength > maxBytes) return (null, Results.StatusCode(StatusCodes.Status413PayloadTooLarge));
    using var buffer = new MemoryStream();
    var chunk = new byte[Math.Min(4096, maxBytes)];
    int read;
    while ((read = await context.Request.Body.ReadAsync(chunk, cancellationToken)) > 0)
    {
        if (buffer.Length + read > maxBytes) return (null, Results.StatusCode(StatusCodes.Status413PayloadTooLarge));
        buffer.Write(chunk, 0, read);
    }

    return (buffer.ToArray(), null);
}

static async Task RemoveBffSessionAsync(HttpContext context)
{
    var authentication = await context.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    var key = authentication.Properties?.Items.TryGetValue(PostgresTicketStore.SessionKey, out var value) == true ? value : null;
    if (key is not null)
    {
        var store = context.RequestServices.GetRequiredService<ITicketStore>();
        await store.RemoveAsync(key);
    }

    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
}

static bool SecureOrigin(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.GetLeftPart(UriPartial.Authority) == value && uri.UserInfo.Length == 0;
static bool LocalPath(string? value) => value is { Length: > 0 } && value.StartsWith('/') && !value.StartsWith("//", StringComparison.Ordinal) && !value.Contains('\\') && !value.Any(char.IsControl);
static async Task<IResult> Forward(HttpResponseMessage? response, CancellationToken cancellationToken)
{
    if (response is null) return Results.Unauthorized();
    using (response)
    {
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent) return Results.NoContent();
        var content = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return Results.Content(System.Text.Encoding.UTF8.GetString(content), "application/json", statusCode: (int)response.StatusCode);
    }
}

#pragma warning disable CA1050 // Top-level entry-point test hook.
public partial class Program;
#pragma warning restore CA1050

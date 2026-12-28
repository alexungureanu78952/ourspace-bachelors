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
using static OurSpace.Bff.Api.BffEndpointHelpers;

if (await Deployment.TryHealthCheckAsync(args)) return;
var builder = WebApplication.CreateBuilder(args);
builder.AddDeploymentConfiguration();
// Media uploads are streamed with tighter per-route limits; keep server headroom above the 50 MiB video cap.
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 55 * 1024 * 1024);
builder.AddPersistentKeys("OurSpace.Bff");
builder.Services.AddProblemDetails();
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
builder.Services.AddDataProtection().SetApplicationName("OurSpace.Bff");
builder.Services.AddOptions<BffSettings>().BindConfiguration("Bff")
    .Validate(settings => SecureOrigin(settings.Authority), "Bff:Authority must be an HTTPS origin.")
    .Validate(settings => SecureOrigin(settings.ProfilesOrigin), "Bff:ProfilesOrigin must be an HTTPS origin.")
    .Validate(settings => SecureOrigin(settings.SocialGraphOrigin), "Bff:SocialGraphOrigin must be an HTTPS origin.")
    .Validate(settings => SecureOrigin(settings.ContentServiceOrigin), "Bff:ContentServiceOrigin must be an HTTPS origin.")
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
builder.Services.AddScoped<ContentServiceBackend>();
builder.Services.AddScoped<BffAccountLifecycleHandler>();
builder.Services.AddHostedService<SessionMaintenance>();
builder.Services.AddHttpClient("identity", client => client.Timeout = TimeSpan.FromSeconds(10))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient("profiles", client => client.Timeout = TimeSpan.FromSeconds(10))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient("socialgraph", client => client.Timeout = TimeSpan.FromSeconds(10))
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient("contentservice", client => client.Timeout = TimeSpan.FromSeconds(10))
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
        options.Scope.Add(ServiceAuthentication.ContentScope);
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
    context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; connect-src 'self'; img-src 'self' data: " + bffSettings.ContentOrigin + "; media-src 'self' " + bffSettings.ContentOrigin + "; font-src 'self'; frame-src " + bffSettings.ContentOrigin + "; form-action 'self' " + bffSettings.Authority + "; frame-ancestors 'none'; base-uri 'none'";
    await next(context);
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.MapBffPublicAccountEndpoints();
app.MapBffPublicProfileEndpoints();
app.MapBffPublicMediaEndpoints();
var api = app.MapGroup("/bff").RequireAuthorization();
api.AddBffApiFilters();
api.MapBffAccountEndpoints();
api.MapProfileEndpoints();
api.MapPublicationEndpoints();
api.MapContentEndpoints();
api.MapRevisionEndpoints();
api.MapBuildEndpoints();
api.MapGenerationEndpoints();
api.MapModerationEndpoints();
api.MapAvatarEndpoints();
api.MapArtifactEndpoints();
api.MapSocialGraphEndpoints();
api.MapPostEndpoints();
app.MapSpaFallback();
app.Run();

#pragma warning disable CA1050 // Top-level entry-point test hook.
public partial class Program;
#pragma warning restore CA1050

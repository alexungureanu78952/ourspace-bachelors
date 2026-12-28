using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace OurSpace.Hosting;

/// <summary>Shared protocol constants for service-to-service authentication and account eligibility.</summary>
public static class ServiceAuthentication
{
    public const string EligibilityAudience = "ourspace.identity";
    public const string EligibilityScope = "ourspace.account-eligibility";
    public const string ProfilesClientId = "ourspace-profiles-service";
    public const string BffClientId = "ourspace-bff-service";
    public const string SocialGraphServiceClientId = "ourspace-social-graph-service";
    public const string SocialGraphScope = "ourspace.social-graph";
    public const string SocialGraphAuthorizationScope = "ourspace.social-graph-authorization";
    public const string ContentServiceClientId = "ourspace-content-service";
    public const string FeedServiceClientId = "ourspace-feed-service";
    public const string MessagingServiceClientId = "ourspace-messaging-service";
    public const string ContentScope = "ourspace.content";
    public const string ContentFeedScope = "ourspace.content-feed";
    public const string ContentWorkerScope = "ourspace.content-worker";
    public const string WorkerClientId = "ourspace-worker";
    public const string AccountVersionClaim = "ourspace:account_version";
}

/// <summary>Minimal authoritative eligibility response; it never contains email or password data.</summary>
public sealed record AccountEligibilitySnapshot(Guid AccountId, string Status, long Version, bool Eligible);

public sealed class AccountEligibilitySettings
{
    public string Authority { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
}

/// <summary>The authority could not be reached, rejected the service credential or returned an unusable response.</summary>
public sealed class AccountEligibilityUnavailableException(string message, Exception? inner = null)
    : Exception(message, inner);

public interface IAccountEligibilityTransport
{
    /// <summary>
    /// Fetches the authoritative eligibility snapshot. Returns null for an unknown account; throws
    /// <see cref="AccountEligibilityUnavailableException"/> when the authority is unavailable.
    /// </summary>
    Task<AccountEligibilitySnapshot?> GetAsync(Guid accountId, long accountVersion, CancellationToken cancellationToken);

    /// <summary>
    /// Fetches the current account status snapshot without checking a caller version. Returns null for an unknown
    /// account; throws <see cref="AccountEligibilityUnavailableException"/> when the authority is unavailable.
    /// </summary>
    Task<AccountEligibilitySnapshot?> GetStatusAsync(Guid accountId, CancellationToken cancellationToken);
}

/// <summary>
/// Calls Identity's internal eligibility endpoint with a cached client-credentials access token. Eligibility
/// decisions are never cached; access tokens are cached only until shortly before expiry.
/// </summary>
public sealed class AccountEligibilityTransport(
    IHttpClientFactory clients,
    IOptions<AccountEligibilitySettings> settings,
    TimeProvider clock) : IAccountEligibilityTransport, IDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private string? accessToken;
    private DateTimeOffset accessTokenExpiresAt;

    public Task<AccountEligibilitySnapshot?> GetAsync(
        Guid accountId, long accountVersion, CancellationToken cancellationToken) =>
        GetSnapshotAsync(accountId,
            "/internal/v1/accounts/" + accountId.ToString("D", CultureInfo.InvariantCulture) +
            "/eligibility?accountVersion=" + accountVersion.ToString(CultureInfo.InvariantCulture),
            cancellationToken);

    public Task<AccountEligibilitySnapshot?> GetStatusAsync(Guid accountId, CancellationToken cancellationToken) =>
        GetSnapshotAsync(accountId,
            "/internal/v1/accounts/" + accountId.ToString("D", CultureInfo.InvariantCulture) + "/status",
            cancellationToken);

    private async Task<AccountEligibilitySnapshot?> GetSnapshotAsync(
        Guid accountId, string path, CancellationToken cancellationToken)
    {
        var token = await GetAccessTokenAsync(cancellationToken);
        var url = settings.Value.Authority.TrimEnd('/') + path;
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendAsync(
            clients.CreateClient("eligibility"), request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        if (!response.IsSuccessStatusCode)
            throw new AccountEligibilityUnavailableException(
                "Identity rejected the eligibility request with status " +
                ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ".");
        try
        {
            var snapshot = await response.Content.ReadFromJsonAsync<AccountEligibilitySnapshot>(cancellationToken);
            if (snapshot is null || snapshot.AccountId != accountId)
                throw new AccountEligibilityUnavailableException("Identity returned an invalid eligibility response.");
            return snapshot;
        }
        catch (JsonException exception)
        {
            throw new AccountEligibilityUnavailableException("Identity returned an invalid eligibility response.", exception);
        }
        catch (HttpRequestException exception)
        {
            throw new AccountEligibilityUnavailableException("Identity returned an unreadable eligibility response.", exception);
        }
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        if (accessToken is not null && clock.GetUtcNow() < accessTokenExpiresAt) return accessToken;
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (accessToken is not null && clock.GetUtcNow() < accessTokenExpiresAt) return accessToken;
            var options = settings.Value;
            using var request = new HttpRequestMessage(HttpMethod.Post, options.Authority.TrimEnd('/') + "/connect/token")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials",
                    ["client_id"] = options.ClientId,
                    ["client_secret"] = options.ClientSecret,
                    ["scope"] = ServiceAuthentication.EligibilityScope,
                }),
            };
            using var response = await SendAsync(clients.CreateClient("eligibility"), request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new AccountEligibilityUnavailableException(
                    "Identity rejected the service credential with status " +
                    ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ".");
            try
            {
                using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
                var token = payload.RootElement.GetProperty("access_token").GetString();
                var expiresIn = ParseExpiresIn(payload.RootElement.GetProperty("expires_in"));
                if (string.IsNullOrEmpty(token) || expiresIn <= 0)
                    throw new AccountEligibilityUnavailableException("Identity returned an invalid service token.");
                var margin = TimeSpan.FromSeconds(Math.Min(30, expiresIn / 4.0));
                accessToken = token;
                accessTokenExpiresAt = clock.GetUtcNow() + TimeSpan.FromSeconds(expiresIn) - margin;
                return token;
            }
            catch (JsonException exception)
            {
                throw new AccountEligibilityUnavailableException("Identity returned an invalid service token response.", exception);
            }
            catch (KeyNotFoundException exception)
            {
                throw new AccountEligibilityUnavailableException("Identity returned an invalid service token response.", exception);
            }
            catch (InvalidOperationException exception)
            {
                throw new AccountEligibilityUnavailableException("Identity returned an invalid service token response.", exception);
            }
            catch (FormatException exception)
            {
                throw new AccountEligibilityUnavailableException("Identity returned an invalid service token response.", exception);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            return await client.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new AccountEligibilityUnavailableException("The identity authority could not be reached.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AccountEligibilityUnavailableException("The identity authority did not respond in time.", exception);
        }
    }

    private static int ParseExpiresIn(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number => value.GetInt32(),
        JsonValueKind.String => int.Parse(value.GetString()!, NumberStyles.None, CultureInfo.InvariantCulture),
        _ => throw new InvalidOperationException("Unsupported expires_in value."),
    };

    public void Dispose()
    {
        gate.Dispose();
        GC.SuppressFinalize(this);
    }
}

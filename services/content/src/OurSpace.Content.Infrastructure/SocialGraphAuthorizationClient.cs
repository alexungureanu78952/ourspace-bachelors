using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using OurSpace.Content.Application;
using OurSpace.Content.Domain;
using OurSpace.Hosting;

namespace OurSpace.Content.Infrastructure;

public sealed class SocialGraphAuthorizationSettings
{
    public string Authority { get; set; } = string.Empty;
    public string Origin { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
}

/// <summary>
/// Client-credentials adapter for Social Graph's authoritative relationship/block decision endpoint. Access
/// tokens are cached only until shortly before expiry; decisions are never cached.
/// </summary>
public sealed class SocialGraphAuthorizationClient(
    IHttpClientFactory clients,
    IOptions<SocialGraphAuthorizationSettings> settings,
    TimeProvider clock) : ISocialGraphClient, IDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private string? accessToken;
    private DateTimeOffset accessTokenExpiresAt;

    public async Task<IReadOnlyList<RelationshipAuthorization>> EvaluateAsync(
        Guid viewerId, IReadOnlyCollection<Guid> targetIds, CancellationToken cancellationToken)
    {
        var ids = targetIds.Distinct().ToArray();
        if (ids.Length == 0) return [];
        var token = await GetAccessTokenAsync(cancellationToken);
        var url = settings.Value.Origin.TrimEnd('/') + "/internal/v1/social-graph/authorization/relationships";
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = JsonContent.Create(new { viewerId, targetIds = ids });
        using var response = await SendAsync(clients.CreateClient("socialgraph"), request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new ContentDependencyUnavailableException(
                "Social Graph rejected the relationship authorization request with status " +
                ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ".");
        try
        {
            var payload = await response.Content.ReadFromJsonAsync<GraphAuthorizationResponse>(cancellationToken);
            if (payload is null || payload.ViewerId != viewerId || payload.Items is null || payload.Items.Count != ids.Length)
                throw new ContentDependencyUnavailableException("Social Graph returned an invalid authorization response.");
            var byTarget = new Dictionary<Guid, RelationshipAuthorization>();
            foreach (var item in payload.Items)
            {
                if (!byTarget.TryAdd(item.TargetId, new RelationshipAuthorization(
                    item.TargetId, item.IsFriend, item.BlockedEitherWay, item.CanInteract)))
                {
                    throw new ContentDependencyUnavailableException("Social Graph returned duplicate authorization items.");
                }
            }

            if (ids.Any(id => !byTarget.ContainsKey(id)))
                throw new ContentDependencyUnavailableException("Social Graph omitted an authorization result.");
            return [.. ids.Select(id => byTarget[id])];
        }
        catch (JsonException exception)
        {
            throw new ContentDependencyUnavailableException("Social Graph returned an invalid authorization response.", exception);
        }
        catch (HttpRequestException exception)
        {
            throw new ContentDependencyUnavailableException("Social Graph returned an unreadable authorization response.", exception);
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
                    ["scope"] = ServiceAuthentication.SocialGraphAuthorizationScope,
                }),
            };
            using var response = await SendAsync(clients.CreateClient("socialgraph"), request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new ContentDependencyUnavailableException(
                    "Identity rejected the content service credential with status " +
                    ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ".");
            try
            {
                using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
                var token = payload.RootElement.GetProperty("access_token").GetString();
                var expiresIn = ParseExpiresIn(payload.RootElement.GetProperty("expires_in"));
                if (string.IsNullOrEmpty(token) || expiresIn <= 0)
                    throw new ContentDependencyUnavailableException("Identity returned an invalid service token.");
                var margin = TimeSpan.FromSeconds(Math.Min(30, expiresIn / 4.0));
                accessToken = token;
                accessTokenExpiresAt = clock.GetUtcNow() + TimeSpan.FromSeconds(expiresIn) - margin;
                return token;
            }
            catch (JsonException exception)
            {
                throw new ContentDependencyUnavailableException("Identity returned an invalid service token response.", exception);
            }
            catch (KeyNotFoundException exception)
            {
                throw new ContentDependencyUnavailableException("Identity returned an invalid service token response.", exception);
            }
            catch (InvalidOperationException exception)
            {
                throw new ContentDependencyUnavailableException("Identity returned an invalid service token response.", exception);
            }
            catch (FormatException exception)
            {
                throw new ContentDependencyUnavailableException("Identity returned an invalid service token response.", exception);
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
            throw new ContentDependencyUnavailableException("The dependency could not be reached.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ContentDependencyUnavailableException("The dependency did not respond in time.", exception);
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

    private sealed record GraphAuthorizationResponse(Guid ViewerId, List<GraphAuthorizationItem>? Items);

    private sealed record GraphAuthorizationItem(
        Guid TargetId, bool IsFriend, bool BlockedEitherWay, bool CanInteract);
}

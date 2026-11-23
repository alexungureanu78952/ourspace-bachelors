using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

namespace OurSpace.Bff.Api;

public sealed class ProfilesBackend(BackendTokens tokens, IHttpClientFactory clients, IOptions<BffSettings> settings)
{
    public Task<HttpResponseMessage?> CreateAsync(HttpContext context, CreateProfileRequest input) =>
        SendAsync(context, HttpMethod.Post, "/api/v1/profiles/", input);

    public Task<HttpResponseMessage?> GetAsync(HttpContext context, Guid id) =>
        SendAsync(context, HttpMethod.Get, "/api/v1/profiles/" + id, null);

    public Task<HttpResponseMessage?> GetMyAsync(HttpContext context) =>
        SendAsync(context, HttpMethod.Get, "/api/v1/profiles/me", null);

    public Task<HttpResponseMessage?> UpdateMyAsync(HttpContext context, UpdateProfileRequest input) =>
        SendAsync(context, HttpMethod.Put, "/api/v1/profiles/me", input);

    /// <summary>Forwards a request without a body to a fixed, server-built Profiles path.</summary>
    public Task<HttpResponseMessage?> SendBodylessAsync(HttpContext context, HttpMethod method, string path) =>
        SendAsync(context, method, path, null);

    /// <summary>Forwards a bounded JSON body unchanged to a fixed, server-built Profiles path.</summary>
    public Task<HttpResponseMessage?> SendJsonAsync(HttpContext context, HttpMethod method, string path, byte[] json)
    {
        var content = new ByteArrayContent(json) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } };
        return SendAsync(context, method, path, content, request =>
        {
            // If-Match belongs to the request headers, not the entity headers, or Clients drop it.
            if (context.Request.Headers.TryGetValue("If-Match", out var ifMatch) && ifMatch.Count == 1)
            {
                request.Headers.TryAddWithoutValidation("If-Match", ifMatch.ToString());
            }
        });
    }

    /// <summary>Forwards a bounded binary body to a fixed, server-built Profiles path.</summary>
    public Task<HttpResponseMessage?> SendBytesAsync(
        HttpContext context, HttpMethod method, string path, byte[] bytes, string contentType) =>
        SendAsync(context, method, path,
            new ByteArrayContent(bytes) { Headers = { ContentType = MediaTypeHeaderValue.Parse(contentType) } });

    /// <summary>Relays the JSON document unchanged; the Profiles API owns the revision schema and its validation.</summary>
    public Task<HttpResponseMessage?> CreateRevisionAsync(HttpContext context, Guid profileId, byte[] json) =>
        SendAsync(context, HttpMethod.Post, $"/api/v1/profiles/{profileId}/revisions",
            new ByteArrayContent(json) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } });

    public Task<HttpResponseMessage?> ListRevisionsAsync(HttpContext context, Guid profileId, string? cursor, int? limit)
    {
        var query = new List<string>(2);
        if (cursor is not null) query.Add("cursor=" + Uri.EscapeDataString(cursor));
        if (limit is { } value) query.Add("limit=" + value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var suffix = query.Count == 0 ? string.Empty : "?" + string.Join('&', query);
        return SendAsync(context, HttpMethod.Get, $"/api/v1/profiles/{profileId}/revisions{suffix}", null);
    }

    /// <summary>Anonymous lookup for a published profile; no application credential is forwarded.</summary>
    public Task<HttpResponseMessage> GetPublicProfileAsync(string handle, CancellationToken cancellationToken) =>
        clients.CreateClient("profiles").GetAsync(
            settings.Value.ProfilesOrigin + "/api/v1/public/profiles/" + Uri.EscapeDataString(handle),
            cancellationToken);

    /// <summary>Anonymous avatar bytes for owner previews and moderator review; the asset id is the capability.</summary>
    public Task<HttpResponseMessage> GetAssetAsync(Guid assetId, CancellationToken cancellationToken) =>
        clients.CreateClient("profiles").GetAsync(
            settings.Value.ProfilesOrigin + "/assets/" + assetId.ToString("D"),
            cancellationToken);

    public Task<HttpResponseMessage?> GetRevisionAsync(HttpContext context, Guid profileId, Guid revisionId) =>
        SendAsync(context, HttpMethod.Get, $"/api/v1/profiles/{profileId}/revisions/{revisionId}", null);

    private async Task<HttpResponseMessage?> SendAsync(
        HttpContext context,
        HttpMethod method,
        string path,
        object? input,
        Action<HttpRequestMessage>? configure = null)
    {
        var token = await tokens.GetAsync(context);
        if (token is null)
        {
            await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return null;
        }
        using var request = new HttpRequestMessage(method, settings.Value.ProfilesOrigin + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = input switch
        {
            null => null,
            HttpContent content => content,
            _ => JsonContent.Create(input, input.GetType()),
        };
        configure?.Invoke(request);
        return await clients.CreateClient("profiles").SendAsync(request, context.RequestAborted);
    }
}

using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

namespace OurSpace.Bff.Api;

public sealed class ContentServiceBackend(BackendTokens tokens, IHttpClientFactory clients, IOptions<BffSettings> settings)
{
    public Task<HttpResponseMessage?> SendBodylessAsync(
        HttpContext context, HttpMethod method, string path, string? ifMatch = null) =>
        SendAsync(context, method, path, null, ifMatch);

    public Task<HttpResponseMessage?> SendJsonAsync(
        HttpContext context, HttpMethod method, string path, byte[] json, string? idempotencyKey = null, string? ifMatch = null)
    {
        var content = new ByteArrayContent(json) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } };
        return SendAsync(context, method, path, content, ifMatch, idempotencyKey);
    }

    public Task<HttpResponseMessage?> SendRawAsync(
        HttpContext context, HttpMethod method, string path, byte[] bytes, string contentType)
    {
        var content = new ByteArrayContent(bytes) { Headers = { ContentType = MediaTypeHeaderValue.Parse(contentType) } };
        return SendAsync(context, method, path, content);
    }

    public async Task<HttpResponseMessage?> GetPublicMediaAsync(Guid mediaId, string variant, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            settings.Value.ContentServiceOrigin + $"/post-media/{mediaId:D}/{Uri.EscapeDataString(variant)}");
        return await clients.CreateClient("contentservice").SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    private async Task<HttpResponseMessage?> SendAsync(
        HttpContext context, HttpMethod method, string path, HttpContent? content, string? ifMatch = null,
        string? idempotencyKey = null)
    {
        var token = await tokens.GetAsync(context);
        if (token is null)
        {
            await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return null;
        }

        using var request = new HttpRequestMessage(method, settings.Value.ContentServiceOrigin + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (!string.IsNullOrEmpty(ifMatch)) request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        if (!string.IsNullOrEmpty(idempotencyKey)) request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        request.Content = content;
        return await clients.CreateClient("contentservice").SendAsync(request, context.RequestAborted);
    }
}

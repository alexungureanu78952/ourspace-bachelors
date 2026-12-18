using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

namespace OurSpace.Bff.Api;

public sealed class SocialGraphBackend(BackendTokens tokens, IHttpClientFactory clients, IOptions<BffSettings> settings)
{
    public Task<HttpResponseMessage?> SendBodylessAsync(HttpContext context, HttpMethod method, string path) =>
        SendAsync(context, method, path, null);

    public Task<HttpResponseMessage?> SendJsonAsync(HttpContext context, HttpMethod method, string path, byte[] json) =>
        SendAsync(context, method, path,
            new ByteArrayContent(json) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } });

    private async Task<HttpResponseMessage?> SendAsync(
        HttpContext context, HttpMethod method, string path, HttpContent? content)
    {
        var token = await tokens.GetAsync(context);
        if (token is null)
        {
            await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return null;
        }

        using var request = new HttpRequestMessage(method, settings.Value.SocialGraphOrigin + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = content;
        return await clients.CreateClient("socialgraph").SendAsync(request, context.RequestAborted);
    }
}

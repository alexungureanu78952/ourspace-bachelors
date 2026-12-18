using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using OurSpace.Bff.Infrastructure;

namespace OurSpace.Bff.Api;

internal static class BffEndpointHelpers
{
    internal static async Task<(byte[]? Body, IResult? Error)> ReadBoundedJsonAsync(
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

    internal static async Task RemoveBffSessionAsync(HttpContext context)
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

    internal static bool SecureOrigin(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.GetLeftPart(UriPartial.Authority) == value && uri.UserInfo.Length == 0;
    internal static bool LocalPath(string? value) => value is { Length: > 0 } && value.StartsWith('/') && !value.StartsWith("//", StringComparison.Ordinal) && !value.Contains('\\') && !value.Any(char.IsControl);
    internal static async Task<IResult> Forward(HttpResponseMessage? response, CancellationToken cancellationToken)
    {
        if (response is null) return Results.Unauthorized();
        using (response)
        {
            if (response.StatusCode == System.Net.HttpStatusCode.NoContent) return Results.NoContent();
            var content = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            return Results.Content(System.Text.Encoding.UTF8.GetString(content), "application/json", statusCode: (int)response.StatusCode);
        }
    }
}

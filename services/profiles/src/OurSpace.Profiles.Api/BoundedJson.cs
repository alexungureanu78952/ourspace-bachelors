using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace OurSpace.Profiles.Api;

/// <summary>Reads a JSON body with an explicit byte limit, before any deserialization work.</summary>
internal static class BoundedJson
{
    public const int RevisionRequestBytes = 128 * 1024;
    public const int ContentRequestBytes = 128 * 1024;

    public static async Task<(T? Value, IResult? Error)> ReadAsync<T>(HttpContext context, int maxBytes) where T : class
    {
        var request = context.Request;
        if (request.ContentLength > maxBytes) return (null, TooLarge());
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = maxBytes;
        if (!request.HasJsonContentType()) return (null, Results.StatusCode(StatusCodes.Status415UnsupportedMediaType));

        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
        {
            if (buffer.Length + read > maxBytes) return (null, TooLarge());
            buffer.Write(chunk, 0, read);
        }

        try
        {
            var options = context.RequestServices.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
            var value = JsonSerializer.Deserialize<T>(buffer.ToArray(), options);
            return value is null ? (null, Malformed("A JSON object is required.")) : (value, null);
        }
        catch (JsonException)
        {
            return (null, Malformed("The request body is not a valid revision document."));
        }
    }

    private static IResult TooLarge() =>
        Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "Request too large");

    private static IResult Malformed(string detail) =>
        Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Malformed request", detail: detail);
}

using OurSpace.Profiles.Application;
using OurSpace.Profiles.Domain;

namespace OurSpace.Profiles.Api;

internal static class ContentEndpoints
{
    public static void MapContentEndpoints(this RouteGroupBuilder profiles)
    {
        profiles.MapGet("/{profileId:guid}/content", async (Guid profileId, HttpContext context, ContentOperations operations, CancellationToken cancellationToken) =>
        {
            var content = await operations.GetAsync(profileId, cancellationToken);
            if (content is null) return Results.NotFound();
            context.Response.Headers.ETag = "\"" + content.Version.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\"";
            return Results.Ok(content);
        });
        profiles.MapPut("/{profileId:guid}/content", async (Guid profileId, HttpContext context, ContentOperations operations, CancellationToken cancellationToken) =>
        {
            var ifMatch = context.Request.Headers.IfMatch.ToString();
            if (string.IsNullOrWhiteSpace(ifMatch)) return Results.StatusCode(StatusCodes.Status428PreconditionRequired);
            var version = ParseIfMatch(ifMatch);
            if (version is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["If-Match"] = ["If-Match must be a strong entity tag with a numeric version."] });
            var (content, error) = await BoundedJson.ReadAsync<ProfileContent>(context, BoundedJson.ContentRequestBytes);
            if (error is not null) return error;
            var normalized = content!.Normalize();
            normalized.Validate();
            var updated = await operations.UpdateAsync(profileId, version.Value, normalized, cancellationToken);
            if (updated is null) return Results.NotFound();
            context.Response.Headers.ETag = "\"" + updated.Version.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\"";
            return Results.Ok(updated);
        });
    }

    private static int? ParseIfMatch(string value)
    {
        var text = value.Trim();
        if (text.StartsWith("W/", StringComparison.Ordinal)) return null;
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"') text = text[1..^1];
        return int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var version) && version > 0
            ? version
            : null;
    }
}

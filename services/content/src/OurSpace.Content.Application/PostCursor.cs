using System.Globalization;
using System.Text;
using OurSpace.Content.Domain;

namespace OurSpace.Content.Application;

public sealed record PostCursor(DateTimeOffset CreatedAt, Guid Id)
{
    public static string Encode(Post post) => Encode(new PostCursor(post.CreatedAt, post.Id));

    public static string Encode(PostCursor cursor)
    {
        var payload = cursor.CreatedAt.UtcTicks.ToString("D19", CultureInfo.InvariantCulture) + ":" +
            cursor.Id.ToString("N");
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(payload))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static PostCursor Decode(string? token)
    {
        if (string.IsNullOrEmpty(token)) throw new InvalidCursorException("Cursor is empty.");
        if (token.Length > 128) throw new InvalidCursorException("Cursor is too long.");
        try
        {
            var padded = token.Replace('-', '+').Replace('_', '/');
            padded += new string('=', (4 - padded.Length % 4) % 4);
            var payload = Encoding.UTF8.GetString(Convert.FromBase64String(padded));
            var parts = payload.Split(':');
            if (parts.Length != 2 ||
                !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) ||
                !Guid.TryParseExact(parts[1], "N", out var id) || id == Guid.Empty)
            {
                throw new InvalidCursorException("Cursor is malformed.");
            }

            return new PostCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id);
        }
        catch (InvalidCursorException)
        {
            throw;
        }
        catch (Exception exception) when (exception is FormatException or ArgumentOutOfRangeException)
        {
            throw new InvalidCursorException("Cursor is malformed.");
        }
    }
}

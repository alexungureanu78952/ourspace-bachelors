using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace OurSpace.Profiles.Domain;

/// <summary>
/// The subset of canonicalJson() from runtime/artifacts/src/assemble.ts needed by the service:
/// objects of strings with keys in UTF-16 code-unit order, strings quoted exactly as ECMAScript JSON.stringify does.
/// </summary>
public static class CanonicalJson
{
    public static string Sha256Hex(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public static string StringObject(IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var builder = new StringBuilder("{");
        var first = true;
        foreach (var (key, value) in values.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (!first) builder.Append(',');
            first = false;
            AppendString(builder, key).Append(':');
            AppendString(builder, value);
        }

        return builder.Append('}').ToString();
    }

    /// <summary>ECMAScript JSON.stringify string quoting for well-formed UTF-16 input.</summary>
    public static StringBuilder AppendString(StringBuilder builder, string value)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(value);
        builder.Append('"');
        foreach (var c in value)
        {
            _ = c switch
            {
                '"' => builder.Append("\\\""),
                '\\' => builder.Append("\\\\"),
                '\b' => builder.Append("\\b"),
                '\f' => builder.Append("\\f"),
                '\n' => builder.Append("\\n"),
                '\r' => builder.Append("\\r"),
                '\t' => builder.Append("\\t"),
                < ' ' => builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)),
                _ => builder.Append(c),
            };
        }

        return builder.Append('"');
    }

    public static bool IsWellFormed(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        for (var i = 0; i < value.Length; i++)
        {
            if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1])) i++;
            else if (char.IsSurrogate(value[i])) return false;
        }

        return true;
    }
}

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OurSpace.Profiles.Domain;

/// <summary>An artifact submission that is inconsistent with its revision or the artifact contract (HTTP 422).</summary>
public sealed class ArtifactRejectedException(string message) : Exception(message);

/// <summary>
/// Checks a worker-submitted artifact before it is stored. The worker is trusted to run the runtime, but the
/// service still binds the artifact to the revision and refuses anything outside the runtime's fixed response
/// policy. It also checks that the inline script and stylesheet are exactly the ones pinned by the CSP, so a
/// compromised or buggy worker cannot widen the executable policy or smuggle extra markup into the document.
/// This is an integrity and provenance check; it does not re-run JSX/CSS validation.
/// </summary>
public static class ArtifactVerifier
{
    private const string ArtifactFormatV1 = "profile-artifact-v1";
    private const string ArtifactFormatV2 = "profile-artifact-v2";
    private const string SourceSchemaV2 = "profile-source-v2";
    private const string DocumentSchemaV1 = "profile-document-v1";
    private const string CompilerVersionV1 = "profile-compiler-v1";
    private const string TreeSchemaV1 = "profile-tree-v1";
    private const string DataSchemaV1 = "profile-data-v1";
    private const string TreeSchemaV2 = "profile-tree-v2";
    private const string DataSchemaV2 = "profile-data-v2";

    // The artifact template is fixed by the runtime. Pinning it here keeps the executable document limited to
    // one style block, one JSON data block and one hash-pinned runtime script.
    private const string HtmlHead =
        "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">" +
        "<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">" +
        "<title>OurSpace profile</title><style>";
    private const string HtmlAfterCss =
        "</style></head><body><div id=\"root\"></div>" +
        "<script id=\"profile-data\" type=\"application/json\">";
    private const string HtmlAfterPayload = "</script><script>";
    private const string HtmlSuffix = "</script></body></html>";

    private static readonly string[] CspDirectiveNames =
    [
        "default-src", "script-src", "style-src", "connect-src", "img-src", "font-src",
        "base-uri", "form-action", "frame-ancestors", "sandbox",
    ];

    private static readonly HashSet<string> AllowedHeaders = new(StringComparer.Ordinal)
    {
        "Content-Type", "Content-Security-Policy", "X-Content-Type-Options", "Referrer-Policy", "Cache-Control",
    };

    private static readonly string[] MetadataFields =
    [
        "artifactFormatVersion", "sourceSchemaVersion", "treeSchemaVersion", "dataSchemaVersion", "runtimeVersion",
        "policyVersion", "sourceDigest", "runtimeDigest", "htmlDigest", "headersDigest",
    ];

    private static readonly string[] MetadataV2Fields =
    [
        "artifactFormatVersion", "sourceSchemaVersion", "documentSchemaVersion", "compilerVersion", "treeSchemaVersion",
        "dataSchemaVersion", "runtimeVersion", "policyVersion", "sourceDigest", "runtimeDigest", "htmlDigest", "headersDigest",
    ];

    public static VerifiedArtifact Verify(ProfileRevision revision, string html, IReadOnlyDictionary<string, string> headers, JsonElement metadata)
    {
        ArgumentNullException.ThrowIfNull(revision);
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(headers);

        if (!CanonicalJson.IsWellFormed(html) || Encoding.UTF8.GetByteCount(html) > ProfileArtifact.MaxHtmlBytes)
        {
            throw new ArtifactRejectedException("Artifact HTML is not well-formed or exceeds the size limit.");
        }

        if (headers.Count != AllowedHeaders.Count || !headers.Keys.All(AllowedHeaders.Contains) ||
            headers.Values.Any(value => value.Any(c => c is '\r' or '\n') || !CanonicalJson.IsWellFormed(value)))
        {
            throw new ArtifactRejectedException("Artifact headers must be exactly the runtime's response policy headers.");
        }

        Require(headers["Content-Type"] == "text/html; charset=utf-8", "Artifact content type is not HTML.");
        Require(headers["X-Content-Type-Options"] == "nosniff", "Artifact must disable content sniffing.");
        Require(headers["Referrer-Policy"] == "no-referrer", "Artifact must disable the referrer.");
        Require(headers["Cache-Control"] == "no-store", "Artifact must not be cached.");

        var document = ArtifactDocument.Parse(html);
        VerifyCsp(headers["Content-Security-Policy"], document.Css, document.Runtime);

        Require(metadata.ValueKind == JsonValueKind.Object, "Artifact metadata must be an object.");
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in metadata.EnumerateObject())
        {
            Require(property.Value.ValueKind == JsonValueKind.String && fields.TryAdd(property.Name, property.Value.GetString()!),
                "Artifact metadata fields must be unique strings.");
        }

        if (fields.Count == MetadataV2Fields.Length && MetadataV2Fields.All(fields.ContainsKey))
        {
            Require(fields["artifactFormatVersion"] == ArtifactFormatV2 && fields["sourceSchemaVersion"] == SourceSchemaV2 &&
                fields["documentSchemaVersion"] == DocumentSchemaV1 && fields["compilerVersion"] == CompilerVersionV1 &&
                fields["treeSchemaVersion"] == TreeSchemaV2 && fields["dataSchemaVersion"] == DataSchemaV2,
                "Artifact v2 format versions do not match profile-artifact-v2.");
            Require(revision.SchemaVersion == SourceSchemaV2 && fields["runtimeVersion"] == revision.RuntimeVersion &&
                fields["policyVersion"] == revision.PolicyVersion, "Artifact versions do not match the revision.");
        }
        else
        {
            Require(fields.Count == MetadataFields.Length && MetadataFields.All(fields.ContainsKey), "Artifact metadata fields do not match a known artifact format.");
            Require(fields["artifactFormatVersion"] == ArtifactFormatV1 && fields["sourceSchemaVersion"] == revision.SchemaVersion &&
                fields["treeSchemaVersion"] == TreeSchemaV1 && fields["dataSchemaVersion"] == DataSchemaV1 &&
                fields["runtimeVersion"] == revision.RuntimeVersion && fields["policyVersion"] == revision.PolicyVersion,
                "Artifact versions do not match the revision.");
        }

        Require(fields["sourceDigest"] == revision.SourceDigest, "Artifact was not built from this revision's source.");
        Require(fields["runtimeDigest"] == CanonicalJson.Sha256Hex(document.Runtime),
            "Artifact runtime digest does not match its executable script.");
        Require(fields["htmlDigest"] == CanonicalJson.Sha256Hex(html), "Artifact HTML digest does not match its bytes.");
        var headersJson = CanonicalJson.StringObject(headers);
        Require(fields["headersDigest"] == CanonicalJson.Sha256Hex(headersJson), "Artifact headers digest does not match its headers.");

        return new VerifiedArtifact(fields["artifactFormatVersion"], fields["runtimeVersion"], fields["policyVersion"], fields["sourceDigest"],
            fields["runtimeDigest"], fields["htmlDigest"], fields["headersDigest"], html, headersJson,
            CanonicalJson.StringObject(fields), new Dictionary<string, string>(headers, StringComparer.Ordinal));
    }

    /// <summary>The three inline pieces the runtime template can contain.</summary>
    private sealed record ArtifactDocument(string Css, string Payload, string Runtime)
    {
        public static ArtifactDocument Parse(string html)
        {
            Require(html.StartsWith(HtmlHead, StringComparison.Ordinal),
                "Artifact HTML does not match the runtime template.");
            var cssEnd = html.IndexOf("</style>", HtmlHead.Length, StringComparison.Ordinal);
            Require(cssEnd >= 0 && html.AsSpan(cssEnd).StartsWith(HtmlAfterCss, StringComparison.Ordinal),
                "Artifact HTML does not match the runtime template.");

            var css = html[HtmlHead.Length..cssEnd];
            var payloadStart = cssEnd + HtmlAfterCss.Length;
            var payloadEnd = html.IndexOf("</script>", payloadStart, StringComparison.Ordinal);
            Require(payloadEnd >= 0 && html.AsSpan(payloadEnd).StartsWith(HtmlAfterPayload, StringComparison.Ordinal),
                "Artifact HTML does not match the runtime template.");

            var payload = html[payloadStart..payloadEnd];
            var runtimeStart = payloadEnd + HtmlAfterPayload.Length;
            Require(html.EndsWith(HtmlSuffix, StringComparison.Ordinal) && html.Length - HtmlSuffix.Length > runtimeStart,
                "Artifact HTML does not match the runtime template.");

            var runtime = html[runtimeStart..(html.Length - HtmlSuffix.Length)];
            // The CSS and JSON are embedded as raw text. Both policies forbid '<', so a closing delimiter can
            // never be smuggled inside them and the fixed template above remains unambiguous.
            Require(!css.Contains('<', StringComparison.Ordinal) && !payload.Contains('<', StringComparison.Ordinal),
                "Artifact embedded CSS or data payload contains unsupported markup.");
            Require(runtime.Length > 0, "Artifact has no executable runtime script.");
            return new ArtifactDocument(css, payload, runtime);
        }
    }

    private static void VerifyCsp(string csp, string css, string runtime)
    {
        var directives = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var part in csp.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var tokens = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Require(tokens.Length > 0 && CspDirectiveNames.Contains(tokens[0]) && directives.TryAdd(tokens[0], tokens[1..]),
                "Artifact CSP must contain exactly the runtime directives once each.");
        }

        Require(directives.Count == CspDirectiveNames.Length, "Artifact CSP is missing a directive.");
        RequireSingle(directives["default-src"], "'none'", "default-src");
        RequireSingle(directives["connect-src"], "'none'", "connect-src");
        RequireSingle(directives["font-src"], "'none'", "font-src");
        RequireSingle(directives["base-uri"], "'none'", "base-uri");
        RequireSingle(directives["form-action"], "'none'", "form-action");

        var scriptHash = SingleHash(directives["script-src"], "script-src");
        Require(scriptHash == Base64Hash(runtime), "Artifact CSP script hash does not match its executable script.");
        var styleHash = SingleHash(directives["style-src"], "style-src");
        Require(styleHash == Base64Hash(css), "Artifact CSP style hash does not match its stylesheet.");

        var imageSources = directives["img-src"];
        if (!(imageSources.Length == 1 && imageSources[0] == "'none'")) RequireOrigin(imageSources, "img-src");
        RequireOrigin(directives["frame-ancestors"], "frame-ancestors");
        RequireSandbox(directives["sandbox"]);
    }

    private static void RequireSingle(string[] tokens, string expected, string directive) =>
        Require(tokens.Length == 1 && tokens[0] == expected, $"Artifact CSP {directive} must be {expected}.");

    private static string SingleHash(string[] tokens, string directive)
    {
        Require(tokens.Length == 1 && tokens[0].StartsWith("'sha256-", StringComparison.Ordinal) &&
            tokens[0].EndsWith('\''), $"Artifact CSP {directive} must allow exactly one SHA-256 source.");
        var value = tokens[0]["'sha256-".Length..^1];
        Require(value.Length == 44 && value.EndsWith('=') && value[..^1].All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '/'),
            $"Artifact CSP {directive} hash is malformed.");
        return value;
    }

    private static void RequireOrigin(string[] tokens, string directive)
    {
        Require(tokens.Length == 1, $"Artifact CSP {directive} must contain one origin.");
        var value = tokens[0];
        Require(Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
            uri.Scheme is "http" or "https" &&
            string.IsNullOrEmpty(uri.UserInfo) &&
            uri.AbsolutePath == "/" && uri.Query.Length == 0 && uri.Fragment.Length == 0 &&
            uri.GetLeftPart(UriPartial.Authority) == value,
            $"Artifact CSP {directive} must be one exact HTTP(S) origin.");
    }

    private static void RequireSandbox(string[] tokens)
    {
        var allowed = tokens is ["allow-scripts"] ||
            tokens is ["allow-scripts", "allow-popups", "allow-popups-to-escape-sandbox"];
        Require(allowed, "Artifact CSP sandbox flags are not the runtime policy.");
    }

    private static string Base64Hash(string value) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new ArtifactRejectedException(message);
    }
}

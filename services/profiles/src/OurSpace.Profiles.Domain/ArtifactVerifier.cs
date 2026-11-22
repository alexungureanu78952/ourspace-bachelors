using System.Text;
using System.Text.Json;

namespace OurSpace.Profiles.Domain;

/// <summary>An artifact submission that is inconsistent with its revision or the artifact contract (HTTP 422).</summary>
public sealed class ArtifactRejectedException(string message) : Exception(message);

/// <summary>
/// Checks a worker-submitted artifact before it is stored. The worker is trusted to run the runtime, but the
/// service still binds the artifact to the revision and refuses headers outside the runtime's fixed response policy.
/// This is an integrity and provenance check; it does not re-run JSX/CSS validation.
/// </summary>
public static class ArtifactVerifier
{
    private const string ArtifactFormatV1 = "profile-artifact-v1";
    private const string TreeSchemaV1 = "profile-tree-v1";
    private const string DataSchemaV1 = "profile-data-v1";

    private static readonly string[] MetadataFields =
    [
        "artifactFormatVersion", "sourceSchemaVersion", "treeSchemaVersion", "dataSchemaVersion", "runtimeVersion",
        "policyVersion", "sourceDigest", "runtimeDigest", "htmlDigest", "headersDigest",
    ];

    // Exactly the headers produced by assembleArtifact. Anything else (for example Set-Cookie) is refused.
    private static readonly HashSet<string> AllowedHeaders = new(StringComparer.Ordinal)
    {
        "Content-Type", "Content-Security-Policy", "X-Content-Type-Options", "Referrer-Policy", "Cache-Control",
    };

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
        var csp = headers["Content-Security-Policy"];
        Require(csp.StartsWith("default-src 'none';", StringComparison.Ordinal) && csp.EndsWith("; sandbox allow-scripts", StringComparison.Ordinal) &&
            csp.Contains("connect-src 'none';", StringComparison.Ordinal), "Artifact CSP does not match the runtime policy.");

        Require(metadata.ValueKind == JsonValueKind.Object, "Artifact metadata must be an object.");
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in metadata.EnumerateObject())
        {
            Require(property.Value.ValueKind == JsonValueKind.String && fields.TryAdd(property.Name, property.Value.GetString()!),
                "Artifact metadata fields must be unique strings.");
        }

        Require(fields.Count == MetadataFields.Length && MetadataFields.All(fields.ContainsKey), "Artifact metadata fields do not match profile-artifact-v1.");
        Require(fields["artifactFormatVersion"] == ArtifactFormatV1 && fields["sourceSchemaVersion"] == revision.SchemaVersion &&
            fields["treeSchemaVersion"] == TreeSchemaV1 && fields["dataSchemaVersion"] == DataSchemaV1 &&
            fields["runtimeVersion"] == revision.RuntimeVersion && fields["policyVersion"] == revision.PolicyVersion,
            "Artifact versions do not match the revision.");
        Require(fields["sourceDigest"] == revision.SourceDigest, "Artifact was not built from this revision's source.");
        Require(IsDigest(fields["runtimeDigest"]), "Artifact runtime digest is malformed.");
        Require(fields["htmlDigest"] == CanonicalJson.Sha256Hex(html), "Artifact HTML digest does not match its bytes.");
        var headersJson = CanonicalJson.StringObject(headers);
        Require(fields["headersDigest"] == CanonicalJson.Sha256Hex(headersJson), "Artifact headers digest does not match its headers.");

        return new VerifiedArtifact(fields["artifactFormatVersion"], fields["runtimeVersion"], fields["policyVersion"], fields["sourceDigest"],
            fields["runtimeDigest"], fields["htmlDigest"], fields["headersDigest"], html, headersJson,
            CanonicalJson.StringObject(fields), new Dictionary<string, string>(headers, StringComparer.Ordinal));
    }

    private static bool IsDigest(string value) => value.Length == 64 && value.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new ArtifactRejectedException(message);
    }
}

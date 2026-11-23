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
    private const string ArtifactFormatV2 = "profile-artifact-v2";
    private const string SourceSchemaV2 = "profile-source-v2";
    private const string DocumentSchemaV1 = "profile-document-v1";
    private const string CompilerVersionV1 = "profile-compiler-v1";
    private const string TreeSchemaV1 = "profile-tree-v1";
    private const string DataSchemaV1 = "profile-data-v1";
    private const string TreeSchemaV2 = "profile-tree-v2";
    private const string DataSchemaV2 = "profile-data-v2";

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
        var sandbox = csp.EndsWith("; sandbox allow-scripts", StringComparison.Ordinal) ||
            csp.EndsWith(
                "; sandbox allow-scripts allow-popups allow-popups-to-escape-sandbox",
                StringComparison.Ordinal);
        Require(csp.StartsWith("default-src 'none';", StringComparison.Ordinal) && sandbox &&
            csp.Contains("connect-src 'none';", StringComparison.Ordinal),
            "Artifact CSP does not match the runtime policy.");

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

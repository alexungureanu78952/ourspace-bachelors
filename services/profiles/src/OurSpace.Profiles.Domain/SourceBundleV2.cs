using System.Text;

namespace OurSpace.Profiles.Domain;

/// <summary>
/// Shape-level view of a profile-source-v2 bundle (PROFILE_DOCUMENT_SPEC.md section 10).
/// A document bundle carries profile.json; an ejected code bundle carries Profile.tsx and styles.css.
/// JSX, document and CSS policy are validated by the runtime worker.
/// </summary>
public sealed class SourceBundleV2
{
    public const string SchemaVersionV2 = "profile-source-v2";
    public const string RuntimeVersionV2 = "profile-runtime-v2";
    public const string PolicyVersionV2 = "profile-policy-v2";
    public const string DocumentEntryPoint = "profile.json";
    public const string CodeEntryPoint = "Profile.tsx";
    public const string ProfileJsonFile = "profile.json";
    public const string ProfileTsxFile = "Profile.tsx";
    public const string StylesFile = "styles.css";
    public const string AuthoringDocument = "document";
    public const string AuthoringCode = "code";

    public const int MaxDocumentJsonLength = 32_768;
    public const int MaxProfileTsxLength = 32_768;
    public const int MaxStylesCssLength = 16_384;
    public const int MaxBundleBytes = 65_536;

    private SourceBundleV2(string authoring, string entryPoint, string documentJson, string profileTsx, string stylesCss)
    {
        SchemaVersion = SchemaVersionV2;
        RuntimeVersion = RuntimeVersionV2;
        PolicyVersion = PolicyVersionV2;
        Authoring = authoring;
        EntryPoint = entryPoint;
        DocumentJson = documentJson;
        ProfileTsx = profileTsx;
        StylesCss = stylesCss;
        CanonicalJson = BuildCanonicalJson();
        Digest = Domain.CanonicalJson.Sha256Hex(CanonicalJson);
    }

    public string SchemaVersion { get; }
    public string RuntimeVersion { get; }
    public string PolicyVersion { get; }
    public string Authoring { get; }
    public string EntryPoint { get; }
    public string DocumentJson { get; }
    public string ProfileTsx { get; }
    public string StylesCss { get; }

    public string CanonicalJson { get; }
    public string Digest { get; }

    public bool IsDocument => Authoring == AuthoringDocument;

    public static SourceBundleV2 CreateDocument(string documentJson) =>
        Create(SchemaVersionV2, RuntimeVersionV2, PolicyVersionV2, DocumentEntryPoint, AuthoringDocument, documentJson, string.Empty, string.Empty);

    public static SourceBundleV2 CreateCode(string profileTsx, string stylesCss) =>
        Create(SchemaVersionV2, RuntimeVersionV2, PolicyVersionV2, CodeEntryPoint, AuthoringCode, string.Empty, profileTsx, stylesCss);

    public static SourceBundleV2 Create(string schemaVersion, string runtimeVersion, string policyVersion, string entryPoint,
        string authoring, string documentJson, string profileTsx, string stylesCss)
    {
        ArgumentNullException.ThrowIfNull(schemaVersion);
        ArgumentNullException.ThrowIfNull(runtimeVersion);
        ArgumentNullException.ThrowIfNull(policyVersion);
        ArgumentNullException.ThrowIfNull(entryPoint);
        ArgumentNullException.ThrowIfNull(authoring);
        ArgumentNullException.ThrowIfNull(documentJson);
        ArgumentNullException.ThrowIfNull(profileTsx);
        ArgumentNullException.ThrowIfNull(stylesCss);
        Require("schemaVersion", schemaVersion, SchemaVersionV2);
        Require("runtimeVersion", runtimeVersion, RuntimeVersionV2);
        Require("policyVersion", policyVersion, PolicyVersionV2);
        if (authoring is not (AuthoringDocument or AuthoringCode))
        {
            throw new RevisionRejectedException("SOURCE_AUTHORING", $"manifest.authoring must be {AuthoringDocument} or {AuthoringCode}.");
        }

        if (authoring == AuthoringDocument)
        {
            Require("entryPoint", entryPoint, DocumentEntryPoint);
            RequireText(ProfileJsonFile, documentJson, MaxDocumentJsonLength);
            if (profileTsx.Length > 0 || stylesCss.Length > 0)
            {
                throw new RevisionRejectedException("SOURCE_FILES", "A document bundle only carries profile.json.");
            }
        }
        else
        {
            Require("entryPoint", entryPoint, CodeEntryPoint);
            RequireText(ProfileTsxFile, profileTsx, MaxProfileTsxLength);
            RequireText(StylesFile, stylesCss, MaxStylesCssLength);
            if (documentJson.Length > 0)
            {
                throw new RevisionRejectedException("SOURCE_FILES", "A code bundle does not carry profile.json.");
            }
        }

        var bundle = new SourceBundleV2(authoring, entryPoint, documentJson, profileTsx, stylesCss);
        RequireBundleSize(bundle);
        return bundle;
    }

    private static void Require(string field, string value, string expected)
    {
        if (value != expected)
        {
            throw new RevisionRejectedException("SOURCE_UNSUPPORTED_VERSION", $"manifest.{field} must be {expected}.");
        }
    }

    private static void RequireBundleSize(SourceBundleV2 bundle)
    {
        if (Encoding.UTF8.GetByteCount(bundle.CanonicalJson) > MaxBundleBytes)
        {
            throw new RevisionRejectedException("SOURCE_BUNDLE_TOO_LARGE", $"The serialized source bundle exceeds {MaxBundleBytes} bytes.");
        }
    }

    private static void RequireText(string file, string value, int maxLength)
    {
        if (value.Length > maxLength)
        {
            throw new RevisionRejectedException("SOURCE_FILE_TOO_LARGE", $"{file} exceeds {maxLength} characters.");
        }

        if (!Domain.CanonicalJson.IsWellFormed(value))
        {
            throw new RevisionRejectedException("SOURCE_INVALID_TEXT", $"{file} contains invalid Unicode text.");
        }
    }

    private string BuildCanonicalJson()
    {
        var builder = new StringBuilder(ProfileTsx.Length + StylesCss.Length + DocumentJson.Length + 256);
        builder.Append("{\"files\":{");
        if (IsDocument)
        {
            AppendPair(builder, ProfileJsonFile, DocumentJson);
        }
        else
        {
            AppendPair(builder, ProfileTsxFile, ProfileTsx).Append(',');
            AppendPair(builder, StylesFile, StylesCss);
        }

        builder.Append("},\"manifest\":{");
        AppendPair(builder, "authoring", Authoring).Append(',');
        AppendPair(builder, "entryPoint", EntryPoint).Append(',');
        AppendPair(builder, "policyVersion", PolicyVersion).Append(',');
        AppendPair(builder, "runtimeVersion", RuntimeVersion).Append(',');
        AppendPair(builder, "schemaVersion", SchemaVersion);
        return builder.Append("}}").ToString();
    }

    private static StringBuilder AppendPair(StringBuilder builder, string key, string value)
    {
        AppendString(builder, key);
        builder.Append(':');
        return AppendString(builder, value);
    }

    private static StringBuilder AppendString(StringBuilder builder, string value) => Domain.CanonicalJson.AppendString(builder, value);
}

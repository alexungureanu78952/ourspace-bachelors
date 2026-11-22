using System.Text;

namespace OurSpace.Profiles.Domain;

/// <summary>
/// Shape-level view of a profile-source-v1 bundle (see docs/RUNTIME_V1_CONTRACT.md).
/// Only versions, file presence, size limits and text well-formedness are enforced here;
/// JSX grammar, CSS and tree policy are validated by the runtime worker.
/// </summary>
public sealed class SourceBundle
{
    public const string SchemaVersionV1 = "profile-source-v1";
    public const string RuntimeVersionV1 = "profile-runtime-v1";
    public const string PolicyVersionV1 = "profile-policy-v1";
    public const string EntryPointV1 = "Profile.tsx";
    public const string ProfileFile = "Profile.tsx";
    public const string StylesFile = "styles.css";

    // Mirrors LIMITS in runtime/contracts/src/policy.ts. String limits count UTF-16 code units, as Zod does.
    public const int MaxProfileTsxLength = 32_768;
    public const int MaxStylesCssLength = 16_384;
    public const int MaxBundleBytes = 65_536;

    private SourceBundle(string schemaVersion, string runtimeVersion, string policyVersion, string entryPoint, string profileTsx, string stylesCss)
    {
        SchemaVersion = schemaVersion;
        RuntimeVersion = runtimeVersion;
        PolicyVersion = policyVersion;
        EntryPoint = entryPoint;
        ProfileTsx = profileTsx;
        StylesCss = stylesCss;
        CanonicalJson = BuildCanonicalJson();
        Digest = Domain.CanonicalJson.Sha256Hex(CanonicalJson);
    }

    public string SchemaVersion { get; }
    public string RuntimeVersion { get; }
    public string PolicyVersion { get; }
    public string EntryPoint { get; }
    public string ProfileTsx { get; }
    public string StylesCss { get; }

    /// <summary>Byte-identical to canonicalJson() in runtime/artifacts/src/assemble.ts.</summary>
    public string CanonicalJson { get; }

    /// <summary>Lowercase hex SHA-256 of the UTF-8 canonical JSON; equals the artifact metadata sourceDigest.</summary>
    public string Digest { get; }

    public static SourceBundle Create(string schemaVersion, string runtimeVersion, string policyVersion, string entryPoint, string profileTsx, string stylesCss)
    {
        ArgumentNullException.ThrowIfNull(schemaVersion);
        ArgumentNullException.ThrowIfNull(runtimeVersion);
        ArgumentNullException.ThrowIfNull(policyVersion);
        ArgumentNullException.ThrowIfNull(entryPoint);
        ArgumentNullException.ThrowIfNull(profileTsx);
        ArgumentNullException.ThrowIfNull(stylesCss);

        RequireVersion("schemaVersion", schemaVersion, SchemaVersionV1);
        RequireVersion("runtimeVersion", runtimeVersion, RuntimeVersionV1);
        RequireVersion("policyVersion", policyVersion, PolicyVersionV1);
        if (entryPoint != EntryPointV1)
        {
            throw new RevisionRejectedException("SOURCE_ENTRY_POINT", $"manifest.entryPoint must be {EntryPointV1}.");
        }

        RequireText(ProfileFile, profileTsx, MaxProfileTsxLength);
        RequireText(StylesFile, stylesCss, MaxStylesCssLength);

        var bundle = new SourceBundle(schemaVersion, runtimeVersion, policyVersion, entryPoint, profileTsx, stylesCss);
        if (Encoding.UTF8.GetByteCount(bundle.CanonicalJson) > MaxBundleBytes)
        {
            throw new RevisionRejectedException("SOURCE_BUNDLE_TOO_LARGE", $"The serialized source bundle exceeds {MaxBundleBytes} bytes.");
        }

        return bundle;
    }

    private static void RequireVersion(string field, string value, string expected)
    {
        if (value != expected)
        {
            throw new RevisionRejectedException("SOURCE_UNSUPPORTED_VERSION", $"manifest.{field} must be {expected}.");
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
        // Keys are sorted by UTF-16 code unit order, matching the runtime's canonical serializer.
        var builder = new StringBuilder(ProfileTsx.Length + StylesCss.Length + 256);
        builder.Append("{\"files\":{");
        AppendPair(builder, ProfileFile, ProfileTsx).Append(',');
        AppendPair(builder, StylesFile, StylesCss);
        builder.Append("},\"manifest\":{");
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

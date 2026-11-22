using System.Text.Json.Serialization;

namespace OurSpace.Profiles.Api;

// Unknown members are rejected, mirroring additionalProperties: false in runtime/contracts/schemas/source.json.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateRevisionRequest(Guid? ParentRevisionId, SourceBundleRequest? Source);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SourceBundleRequest(SourceManifestRequest? Manifest, SourceFilesRequest? Files);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SourceManifestRequest(string? SchemaVersion, string? RuntimeVersion, string? PolicyVersion, string? EntryPoint, string? Authoring);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SourceFilesRequest(
    [property: JsonPropertyName("Profile.tsx")] string? ProfileTsx,
    [property: JsonPropertyName("styles.css")] string? StylesCss,
    [property: JsonPropertyName("profile.json")] string? ProfileJson);

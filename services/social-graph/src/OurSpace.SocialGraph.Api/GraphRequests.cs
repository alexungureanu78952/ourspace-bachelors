using System.Text.Json.Serialization;

namespace OurSpace.SocialGraph.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SendFriendRequestRequest(Guid? AddresseeId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RelationshipBatchRequest(List<Guid>? AccountIds);

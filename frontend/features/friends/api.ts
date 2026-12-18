import { getCsrf } from '@/shared/api/http';

// ── Social graph (private relationships) ─────────────────────────────────────

export type FriendRequestItem = {
  id: string;
  requesterId: string;
  addresseeId: string;
  status: string;
  createdAt: string;
  respondedAt: string | null;
};

export type FriendItem = {
  friendshipId: string;
  friendId: string;
  since: string;
};

export type BlockItem = {
  blockId: string;
  blockedId: string;
  since: string;
};

export type ProfileSummary = {
  ownerId: string;
  handle: string;
  displayName: string;
  avatarAssetId: string | null;
};

export type RelationshipItem = {
  userId: string;
  isFriend: boolean;
  pendingIncoming: boolean;
  pendingOutgoing: boolean;
  blockedByMe: boolean;
  pendingRequestId: string | null;
};

export type PersonSearchResult = {
  profile: ProfileSummary;
  relationship: RelationshipItem;
};

export class GraphApiError extends Error {
  constructor(
    message: string,
    readonly status: number,
  ) {
    super(message);
    this.name = 'GraphApiError';
  }
}

async function graphError(res: Response, fallback: string): Promise<Error> {
  const err = (await res.json().catch(() => ({}))) as { detail?: string; title?: string };
  return new GraphApiError(err.detail ?? err.title ?? `${fallback} (${res.status}).`, res.status);
}

async function graphGet<T>(path: string): Promise<T> {
  const res = await fetch(path, { cache: 'no-store' });
  if (!res.ok) throw await graphError(res, 'Loading relationships failed');
  return res.json() as Promise<T>;
}

async function graphMutate<T>(
  path: string,
  method: 'POST' | 'DELETE',
  body?: unknown,
): Promise<T | null> {
  const csrf = await getCsrf();
  const res = await fetch(path, {
    method,
    headers: {
      'X-CSRF-TOKEN': csrf,
      ...(body === undefined ? {} : { 'Content-Type': 'application/json' }),
    },
    ...(body === undefined ? {} : { body: JSON.stringify(body) }),
    cache: 'no-store',
  });
  if (!res.ok) throw await graphError(res, 'Relationship update failed');
  return res.status === 204 ? null : (res.json() as Promise<T>);
}

export function getIncomingFriendRequests(): Promise<FriendRequestItem[]> {
  return graphGet('/bff/social-graph/friend-requests/incoming');
}

export function getOutgoingFriendRequests(): Promise<FriendRequestItem[]> {
  return graphGet('/bff/social-graph/friend-requests/outgoing');
}

export function getFriends(): Promise<FriendItem[]> {
  return graphGet('/bff/social-graph/friends');
}

export function getBlocks(): Promise<BlockItem[]> {
  return graphGet('/bff/social-graph/blocks');
}

export async function searchProfiles(query: string): Promise<ProfileSummary[]> {
  const res = await fetch(`/bff/profiles/search?q=${encodeURIComponent(query)}`, {
    cache: 'no-store',
  });
  if (!res.ok) throw await graphError(res, 'Search failed');
  return res.json() as Promise<ProfileSummary[]>;
}

export async function getProfileSummaries(ownerIds: string[]): Promise<ProfileSummary[]> {
  if (ownerIds.length === 0) return [];
  return (
    (await graphMutate<ProfileSummary[]>('/bff/profiles/summaries', 'POST', { ownerIds })) ?? []
  );
}

export async function getRelationships(accountIds: string[]): Promise<RelationshipItem[]> {
  if (accountIds.length === 0) return [];
  return (
    (await graphMutate<RelationshipItem[]>('/bff/social-graph/relationships/batch', 'POST', {
      accountIds,
    })) ?? []
  );
}

export async function searchPeople(query: string): Promise<PersonSearchResult[]> {
  const profiles = await searchProfiles(query);
  if (profiles.length === 0) return [];
  const relationships = await getRelationships(profiles.map((profile) => profile.ownerId));
  const byAccount = new Map(relationships.map((item) => [item.userId, item]));
  return profiles.map((profile) => ({
    profile,
    relationship: byAccount.get(profile.ownerId) ?? {
      userId: profile.ownerId,
      isFriend: false,
      pendingIncoming: false,
      pendingOutgoing: false,
      blockedByMe: false,
      pendingRequestId: null,
    },
  }));
}

export async function sendFriendRequest(addresseeId: string): Promise<void> {
  await graphMutate('/bff/social-graph/friend-requests', 'POST', { addresseeId });
}

export async function acceptFriendRequest(requestId: string): Promise<void> {
  await graphMutate(`/bff/social-graph/friend-requests/${requestId}/accept`, 'POST');
}

export async function declineFriendRequest(requestId: string): Promise<void> {
  await graphMutate(`/bff/social-graph/friend-requests/${requestId}/decline`, 'POST');
}

export async function cancelFriendRequest(requestId: string): Promise<void> {
  await graphMutate(`/bff/social-graph/friend-requests/${requestId}/cancel`, 'POST');
}

export async function removeFriend(friendId: string): Promise<void> {
  await graphMutate(`/bff/social-graph/friends/${friendId}`, 'DELETE');
}

export async function blockUser(blockedId: string): Promise<void> {
  await graphMutate(`/bff/social-graph/blocks/${blockedId}`, 'POST');
}

export async function unblockUser(blockedId: string): Promise<void> {
  await graphMutate(`/bff/social-graph/blocks/${blockedId}`, 'DELETE');
}

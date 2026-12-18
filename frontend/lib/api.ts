export type Profile = {
  id: string;
  ownerId: string;
  displayName: string;
  handle: string;
  bio: string;
  createdAt: string;
};

export type CurrentUser = {
  userId: string;
  name: string | null;
};

export async function getMe(): Promise<CurrentUser | null> {
  const res = await fetch('/bff/me', { cache: 'no-store' });
  if (res.status === 401) return null;
  if (!res.ok) throw new Error(`/bff/me failed: ${res.status}`);
  return res.json() as Promise<CurrentUser>;
}

async function getCsrf(): Promise<string> {
  const res = await fetch('/bff/csrf', { cache: 'no-store' });
  if (!res.ok) throw new Error('Failed to get CSRF token');
  const data = (await res.json()) as { token: string };
  return data.token;
}

export async function getMyProfile(): Promise<Profile | null> {
  const res = await fetch('/bff/profiles/me', { cache: 'no-store' });
  if (res.status === 401 || res.status === 404) return null;
  if (!res.ok) throw new Error(`/bff/profiles/me failed: ${res.status}`);
  return res.json() as Promise<Profile>;
}

export async function createProfile(
  displayName: string,
  bio: string,
  handle?: string,
): Promise<Profile> {
  const csrf = await getCsrf();
  const res = await fetch('/bff/profiles', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf },
    body: JSON.stringify({ displayName, bio, handle: handle?.trim() || null }),
    cache: 'no-store',
  });
  if (!res.ok) {
    const err = (await res.json().catch(() => ({}))) as { title?: string };
    throw new Error(err?.title ?? 'Failed to create profile.');
  }
  return res.json() as Promise<Profile>;
}

export async function updateProfile(displayName: string, bio: string): Promise<Profile> {
  const csrf = await getCsrf();
  const res = await fetch('/bff/profiles/me', {
    method: 'PUT',
    headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf },
    body: JSON.stringify({ displayName, bio }),
    cache: 'no-store',
  });
  if (!res.ok) {
    const err = (await res.json().catch(() => ({}))) as { title?: string };
    throw new Error(err?.title ?? 'Failed to update profile.');
  }
  return res.json() as Promise<Profile>;
}

// ── Profile content (profile-data-v2) ───────────────────────────────────────

export type ProfileContent = {
  schemaVersion: 'profile-data-v2';
  displayName: string;
  tagline: string;
  mood: string;
  bio: string;
  sections: { id: string; heading: string; body: string }[];
  lists: { id: string; title: string; items: string[] }[];
  facts: { id: string; title: string; items: { label: string; value: string }[] }[];
  links: { id: string; label: string; url: string }[];
  avatar: { assetId: string; alt: string } | null;
};

export type ProfileContentResponse = { version: number; content: ProfileContent };

export class VersionConflictError extends Error {
  constructor() {
    super('The content version is stale.');
    this.name = 'VersionConflictError';
  }
}

export async function getProfileContent(profileId: string): Promise<ProfileContentResponse> {
  const res = await fetch(`/bff/profiles/${profileId}/content`, { cache: 'no-store' });
  if (!res.ok) throw new Error(`Loading profile content failed: ${res.status}`);
  return res.json() as Promise<ProfileContentResponse>;
}

export type AvatarJob = {
  jobId: string;
  status: 'queued' | 'processing' | 'completed' | 'failed';
  assetId: string | null;
  failureReason: string | null;
};

export async function uploadAvatar(profileId: string, file: File): Promise<AvatarJob> {
  const csrf = await getCsrf();
  const res = await fetch(`/bff/profiles/${profileId}/avatar`, {
    method: 'POST',
    headers: { 'Content-Type': file.type || 'application/octet-stream', 'X-CSRF-TOKEN': csrf },
    body: file,
    cache: 'no-store',
  });
  if (!res.ok) {
    const error = (await res.json().catch(() => ({}))) as { title?: string; detail?: string };
    throw new Error(error.detail ?? error.title ?? `Avatar upload failed: ${res.status}`);
  }
  return res.json() as Promise<AvatarJob>;
}

export async function getAvatarJob(profileId: string, jobId: string): Promise<AvatarJob> {
  const res = await fetch(`/bff/profiles/${profileId}/avatar-jobs/${jobId}`, { cache: 'no-store' });
  if (!res.ok) throw new Error(`Loading the avatar job failed: ${res.status}`);
  return res.json() as Promise<AvatarJob>;
}

export function assetUrl(assetId: string): string {
  return `/bff/assets/${assetId}`;
}

export async function updateProfileContent(
  profileId: string,
  version: number,
  content: ProfileContent,
): Promise<ProfileContentResponse> {
  const csrf = await getCsrf();
  const res = await fetch(`/bff/profiles/${profileId}/content`, {
    method: 'PUT',
    headers: {
      'Content-Type': 'application/json',
      'X-CSRF-TOKEN': csrf,
      'If-Match': `"${version}"`,
    },
    body: JSON.stringify(content),
    cache: 'no-store',
  });
  if (res.status === 412) throw new VersionConflictError();
  if (!res.ok) {
    const err = (await res.json().catch(() => ({}))) as { title?: string };
    throw new Error(err?.title ?? `Saving profile content failed: ${res.status}`);
  }
  return res.json() as Promise<ProfileContentResponse>;
}

export async function updateHandle(handle: string): Promise<Profile> {
  const csrf = await getCsrf();
  const res = await fetch('/bff/profiles/me/handle', {
    method: 'PUT',
    headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf },
    body: JSON.stringify({ handle }),
    cache: 'no-store',
  });
  if (!res.ok) {
    const err = (await res.json().catch(() => ({}))) as { title?: string };
    throw new Error(err?.title ?? 'Failed to update the username.');
  }
  return res.json() as Promise<Profile>;
}

export type PublicProfile = {
  profileId: string;
  handle: string;
  displayName: string;
  avatarAssetId: string | null;
  pageUrl: string;
};

export async function getPublicProfile(handle: string): Promise<PublicProfile | null> {
  const res = await fetch(`/bff/public/profiles/${encodeURIComponent(handle)}`, {
    cache: 'no-store',
  });
  if (res.status === 404) return null;
  if (!res.ok) throw new Error(`Loading the public profile failed: ${res.status}`);
  return res.json() as Promise<PublicProfile>;
}

export async function signOut(): Promise<void> {
  // Sign-out must be a real browser navigation so the BFF can redirect through
  // the OIDC end-session endpoint and clear the identity server session.
  // A fetch() call keeps the redirect chain inside the browser's HTTP client
  // and the OIDC session is never cleared, causing silent re-authentication.
  const csrf = await getCsrf();
  const form = document.createElement('form');
  form.method = 'POST';
  form.action = '/bff/logout';
  const token = document.createElement('input');
  token.type = 'hidden';
  token.name = '__RequestVerificationToken';
  token.value = csrf;
  form.appendChild(token);
  document.body.appendChild(form);
  form.submit();
}

// ── Profile source revisions, builds and previews ────────────────────────────

export type SourceFiles = { 'Profile.tsx': string; 'styles.css': string };

export type Revision = {
  id: string;
  profileId: string;
  parentRevisionId: string | null;
  origin: 'manual' | 'ai' | 'repair';
  sourceDigest: string;
  createdAt: string;
  source: {
    manifest: Record<string, string>;
    files: Record<string, string>;
  };
};

export type RevisionSummary = Omit<Revision, 'source'>;

export type BuildDiagnostic = {
  code: string;
  severity: 'error' | 'warning';
  message: string;
  path: string;
  recommendation: string | null;
};

export type BuildJob = {
  id: string;
  status: 'queued' | 'running' | 'succeeded' | 'failed' | 'rejected' | 'cancelled';
  attemptCount: number;
  artifactId: string | null;
  diagnostics: BuildDiagnostic[];
};

export const SOURCE_MANIFEST = {
  schemaVersion: 'profile-source-v1',
  runtimeVersion: 'profile-runtime-v1',
  policyVersion: 'profile-policy-v1',
  entryPoint: 'Profile.tsx',
} as const;

async function postJson<T>(path: string, body?: unknown): Promise<T> {
  const csrf = await getCsrf();
  const res = await fetch(path, {
    method: 'POST',
    headers: {
      'X-CSRF-TOKEN': csrf,
      ...(body === undefined ? {} : { 'Content-Type': 'application/json' }),
    },
    ...(body === undefined ? {} : { body: JSON.stringify(body) }),
    cache: 'no-store',
  });
  if (!res.ok) {
    const err = (await res.json().catch(() => ({}))) as { detail?: string; title?: string };
    throw new Error(err.detail ?? err.title ?? `Request failed (${res.status}).`);
  }
  return res.json() as Promise<T>;
}

export const DOCUMENT_MANIFEST = {
  schemaVersion: 'profile-source-v2',
  runtimeVersion: 'profile-runtime-v2',
  policyVersion: 'profile-policy-v2',
  entryPoint: 'profile.json',
  authoring: 'document',
} as const;

/** Saves a profile-document-v1 as a profile-source-v2 revision. */
export function createDocumentRevision(
  profileId: string,
  document: unknown,
  parentRevisionId: string | null,
): Promise<Revision> {
  return postJson<Revision>(`/bff/profiles/${profileId}/revisions`, {
    parentRevisionId,
    source: { manifest: DOCUMENT_MANIFEST, files: { 'profile.json': JSON.stringify(document) } },
  });
}

export async function getLatestRevision(profileId: string): Promise<Revision | null> {
  const res = await fetch(`/bff/profiles/${profileId}/revisions?limit=1`, { cache: 'no-store' });
  if (!res.ok) throw new Error(`Loading revisions failed: ${res.status}`);
  const page = (await res.json()) as { items: RevisionSummary[] };
  const latest = page.items[0];
  if (!latest) return null;
  const full = await fetch(`/bff/profiles/${profileId}/revisions/${latest.id}`, {
    cache: 'no-store',
  });
  if (!full.ok) throw new Error(`Loading revision failed: ${full.status}`);
  return full.json() as Promise<Revision>;
}

export function createRevision(
  profileId: string,
  files: SourceFiles,
  parentRevisionId: string | null,
): Promise<Revision> {
  return postJson<Revision>(`/bff/profiles/${profileId}/revisions`, {
    parentRevisionId,
    source: { manifest: SOURCE_MANIFEST, files },
  });
}

export type CurrentPage = {
  artifactId: string;
  revisionId: string;
  builtAt: string;
  url: string;
  expiresAt: string;
};

export type PublicationFinding = {
  code: string;
  severity: 'error' | 'warning';
  message: string;
  path: string;
  recommendation: string | null;
};

export type PublicationValidation = {
  artifactId: string;
  revisionId: string;
  builtAt: string;
  contentVersion: number;
  currentContentVersion: number;
  errors: PublicationFinding[];
  warnings: PublicationFinding[];
};

export type Publication = {
  profileId: string;
  artifactId: string | null;
  version: number;
  updatedAt: string | null;
  updatedBy: string | null;
  moderationStatus: 'pending_ai' | 'pending_human' | 'approved' | 'rejected' | null;
  moderationReason: string | null;
  moderationReviewId: string | null;
};

export type PublicationAudit = {
  id: string;
  profileId: string;
  actorId: string;
  action: 'publish' | 'unpublish' | 'rollback';
  previousArtifactId: string | null;
  newArtifactId: string | null;
  publicationVersion: number;
  createdAt: string;
  correlationId: string;
  newArtifactCreatedAt: string | null;
  newArtifactRevisionId: string | null;
  newArtifactPurged: boolean;
};

export type ArtifactRevocation = {
  id: string;
  artifactId: string;
  profileId: string;
  revokedBy: string;
  reason: string;
  createdAt: string;
};

export type ModerationReview = {
  id: string;
  profileId: string;
  artifactId: string;
  status: string;
  reason: string | null;
  categories: string | null;
  appealNotes: string | null;
  humanNotes: string | null;
  displayName: string | null;
  handle: string | null;
  createdAt: string;
  updatedAt: string;
};

export async function getModerationAccess(): Promise<boolean> {
  const res = await fetch('/bff/moderation/access', { cache: 'no-store' });
  if (!res.ok) return false;
  const body = (await res.json()) as { moderator?: boolean };
  return body.moderator === true;
}

export type ModerationReviewDetail = {
  review: ModerationReview;
  content: ProfileContent;
  handle: string;
  displayName: string;
};

export async function getModerationReview(id: string): Promise<ModerationReviewDetail> {
  const res = await fetch(`/bff/moderation/reviews/${id}`, { cache: 'no-store' });
  if (!res.ok) throw new Error(`Loading the moderation review failed: ${res.status}`);
  return res.json() as Promise<ModerationReviewDetail>;
}

export async function getModerationReviews(): Promise<ModerationReview[]> {
  const res = await fetch('/bff/moderation/reviews', { cache: 'no-store' });
  if (!res.ok) throw new Error(`Loading moderation queue failed: ${res.status}`);
  return res.json() as Promise<ModerationReview[]>;
}

export async function decideModeration(
  reviewId: string,
  approve: boolean,
  notes: string,
): Promise<ModerationReview> {
  const csrf = await getCsrf();
  const res = await fetch(`/bff/moderation/reviews/${reviewId}/decision`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf },
    body: JSON.stringify({ approve, notes }),
    cache: 'no-store',
  });
  if (!res.ok) {
    const error = (await res.json().catch(() => ({}))) as { title?: string };
    throw new Error(error.title ?? `Moderation decision failed: ${res.status}`);
  }
  return res.json() as Promise<ModerationReview>;
}

export async function appealModeration(reviewId: string, notes: string): Promise<ModerationReview> {
  const csrf = await getCsrf();
  const res = await fetch(`/bff/moderation/reviews/${reviewId}/appeal`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf },
    body: JSON.stringify({ notes }),
    cache: 'no-store',
  });
  if (!res.ok) {
    const error = (await res.json().catch(() => ({}))) as { title?: string; detail?: string };
    throw new Error(error.detail ?? error.title ?? `Moderation appeal failed: ${res.status}`);
  }
  return res.json() as Promise<ModerationReview>;
}

export async function getPublication(profileId: string): Promise<Publication> {
  const res = await fetch(`/bff/profiles/${profileId}/publication`, { cache: 'no-store' });
  if (!res.ok) throw new Error(`Loading publication failed: ${res.status}`);
  return res.json() as Promise<Publication>;
}

export async function getPublicationHistory(profileId: string): Promise<PublicationAudit[]> {
  const res = await fetch(`/bff/profiles/${profileId}/publication/history`, { cache: 'no-store' });
  if (!res.ok) throw new Error(`Loading publication history failed: ${res.status}`);
  return res.json() as Promise<PublicationAudit[]>;
}

export async function revokeArtifact(
  artifactId: string,
  reason: string,
): Promise<ArtifactRevocation> {
  const csrf = await getCsrf();
  const res = await fetch(`/bff/artifacts/${artifactId}/revocation`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf },
    body: JSON.stringify({ reason }),
    cache: 'no-store',
  });
  if (!res.ok) {
    const error = (await res.json().catch(() => ({}))) as { title?: string; detail?: string };
    throw new Error(error.detail ?? error.title ?? `Revocation failed: ${res.status}`);
  }
  return res.json() as Promise<ArtifactRevocation>;
}

export async function getPublicationValidation(
  profileId: string,
  artifactId?: string,
): Promise<PublicationValidation> {
  const query = artifactId ? `?artifactId=${encodeURIComponent(artifactId)}` : '';
  const res = await fetch(`/bff/profiles/${profileId}/publication/validation${query}`, {
    cache: 'no-store',
  });
  if (!res.ok) throw new Error(`Loading publication validation failed: ${res.status}`);
  return res.json() as Promise<PublicationValidation>;
}

export async function publishArtifact(
  profileId: string,
  version: number,
  artifactId: string | null,
  acceptWarnings: boolean,
  acceptModeration: boolean,
): Promise<Publication> {
  const csrf = await getCsrf();
  const res = await fetch(`/bff/profiles/${profileId}/publication`, {
    method: 'PUT',
    headers: {
      'Content-Type': 'application/json',
      'X-CSRF-TOKEN': csrf,
      'If-Match': `"${version}"`,
    },
    body: JSON.stringify({ artifactId, acceptWarnings, acceptModeration }),
    cache: 'no-store',
  });
  if (!res.ok) {
    const problem = (await res.json().catch(() => ({}))) as {
      code?: string;
      title?: string;
      validation?: PublicationValidation;
    };
    throw new PublicationError(
      problem.code ?? 'PUBLICATION_FAILED',
      problem.title ?? `Publishing failed: ${res.status}`,
      problem.validation,
    );
  }
  return res.json() as Promise<Publication>;
}

export class PublicationError extends Error {
  constructor(
    readonly code: string,
    message: string,
    readonly validation?: PublicationValidation,
  ) {
    super(message);
    this.name = 'PublicationError';
  }
}

export async function getCurrentPage(profileId: string): Promise<CurrentPage | null> {
  const res = await fetch(`/bff/profiles/${profileId}/page`, { cache: 'no-store' });
  if (res.status === 404) return null;
  if (!res.ok) throw new Error(`Loading the profile page failed: ${res.status}`);
  return res.json() as Promise<CurrentPage>;
}

export function startBuild(profileId: string, revisionId: string): Promise<BuildJob> {
  return postJson<BuildJob>(`/bff/profiles/${profileId}/revisions/${revisionId}/build-jobs`);
}

/** Rebuilds the latest revision, for example after content changed. Returns null when there is no revision. */
export async function rebuildLatest(
  profileId: string,
  onUpdate?: (job: BuildJob) => void,
): Promise<BuildJob | null> {
  const latest = await getLatestRevision(profileId);
  if (!latest) return null;
  let job = await startBuild(profileId, latest.id);
  onUpdate?.(job);
  for (let i = 0; i < 120 && (job.status === 'queued' || job.status === 'running'); i++) {
    await new Promise((resolve) => setTimeout(resolve, 1000));
    job = await getBuild(job.id);
    onUpdate?.(job);
  }
  return job;
}

export async function getBuild(jobId: string): Promise<BuildJob> {
  const res = await fetch(`/bff/build-jobs/${jobId}`, { cache: 'no-store' });
  if (!res.ok) throw new Error(`Loading build failed: ${res.status}`);
  return res.json() as Promise<BuildJob>;
}

async function waitForRenderJob(jobId: string): Promise<void> {
  for (let attempt = 0; attempt < 180; attempt++) {
    const job = await getBuild(jobId);
    if (job.status === 'succeeded') return;
    if (job.status === 'failed' || job.status === 'rejected' || job.status === 'cancelled') {
      throw new Error(job.diagnostics[0]?.message ?? 'Re-rendering the old version failed.');
    }
    await new Promise((resolve) => setTimeout(resolve, 1000));
  }
  throw new Error('Re-rendering the old version took too long.');
}

export async function createPreview(
  artifactId: string,
): Promise<{ url: string; expiresAt: string }> {
  for (let attempt = 0; attempt < 120; attempt++) {
    const csrf = await getCsrf();
    const res = await fetch(`/bff/artifacts/${artifactId}/preview-sessions`, {
      method: 'POST',
      headers: { 'X-CSRF-TOKEN': csrf },
      cache: 'no-store',
    });
    if (res.status === 202) {
      const job = (await res.json()) as { jobId: string };
      await waitForRenderJob(job.jobId);
      continue;
    }
    if (!res.ok) throw new Error(`Creating preview failed: ${res.status}`);
    return res.json() as Promise<{ url: string; expiresAt: string }>;
  }
  throw new Error('Preparing the old version took too long.');
}

export async function restorePublication(
  profileId: string,
  version: number,
  artifactId: string,
): Promise<Publication> {
  for (let attempt = 0; attempt < 120; attempt++) {
    const csrf = await getCsrf();
    const res = await fetch(`/bff/profiles/${profileId}/publication/restore`, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        'X-CSRF-TOKEN': csrf,
        'If-Match': `"${version}"`,
      },
      body: JSON.stringify({ artifactId }),
      cache: 'no-store',
    });
    if (res.status === 202) {
      const job = (await res.json()) as { jobId: string };
      await waitForRenderJob(job.jobId);
      continue;
    }
    if (!res.ok) {
      const error = (await res.json().catch(() => ({}))) as { detail?: string; title?: string };
      throw new Error(error.detail ?? error.title ?? `Restoring failed: ${res.status}`);
    }
    return res.json() as Promise<Publication>;
  }
  throw new Error('Preparing the old version took too long.');
}

// ── AI generation runs ────────────────────────────────────────────────────────

export type GenerationMode = 'document' | 'plan' | 'theme' | 'ranked' | 'repair';

export type GenerationRun = {
  id: string;
  status: 'queued' | 'generating' | 'building' | 'succeeded' | 'failed' | 'exhausted' | 'cancelled';
  mode: GenerationMode;
  templateId: string | null;
  modelCalls: number;
  maxModelCalls: number;
  tokensUsed: number;
  currentRevisionId: string | null;
  resultArtifactId: string | null;
  diagnostics: BuildDiagnostic[];
  alternatives: string[];
};

export function startGeneration(
  profileId: string,
  prompt: string,
  baseRevisionId: string | null,
  mode: GenerationMode = 'document',
  templateId: string | null = null,
): Promise<GenerationRun> {
  return postJson<GenerationRun>(`/bff/profiles/${profileId}/generation-runs`, {
    prompt,
    baseRevisionId,
    mode,
    templateId,
  });
}

export async function getGeneration(runId: string): Promise<GenerationRun> {
  const res = await fetch(`/bff/generation-runs/${runId}`, { cache: 'no-store' });
  if (!res.ok) throw new Error(`Loading generation failed: ${res.status}`);
  return res.json() as Promise<GenerationRun>;
}

export function cancelGeneration(runId: string): Promise<GenerationRun> {
  return postJson<GenerationRun>(`/bff/generation-runs/${runId}/cancellation`);
}

export async function getRevision(profileId: string, revisionId: string): Promise<Revision> {
  const res = await fetch(`/bff/profiles/${profileId}/revisions/${revisionId}`, {
    cache: 'no-store',
  });
  if (!res.ok) throw new Error(`Loading revision failed: ${res.status}`);
  return res.json() as Promise<Revision>;
}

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

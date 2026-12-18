import { getCsrf, postJson } from './http';
import type { BuildJob, Revision, RevisionSummary, SourceFiles } from './types';

// ── Profile source revisions, builds and previews ────────────────────────────

export const SOURCE_MANIFEST = {
  schemaVersion: 'profile-source-v1',
  runtimeVersion: 'profile-runtime-v1',
  policyVersion: 'profile-policy-v1',
  entryPoint: 'Profile.tsx',
} as const;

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

export async function waitForRenderJob(jobId: string): Promise<void> {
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

export async function getRevision(profileId: string, revisionId: string): Promise<Revision> {
  const res = await fetch(`/bff/profiles/${profileId}/revisions/${revisionId}`, {
    cache: 'no-store',
  });
  if (!res.ok) throw new Error(`Loading revision failed: ${res.status}`);
  return res.json() as Promise<Revision>;
}

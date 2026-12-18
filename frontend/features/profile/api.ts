import { getCsrf } from '@/shared/api/http';
import { waitForRenderJob } from '@/shared/api/revisions';
import type { Profile } from '@/shared/api/types';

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

export async function getCurrentPage(profileId: string): Promise<CurrentPage | null> {
  const res = await fetch(`/bff/profiles/${profileId}/page`, { cache: 'no-store' });
  if (res.status === 404) return null;
  if (!res.ok) throw new Error(`Loading the profile page failed: ${res.status}`);
  return res.json() as Promise<CurrentPage>;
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

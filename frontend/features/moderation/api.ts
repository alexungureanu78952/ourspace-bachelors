import { getCsrf } from '@/shared/api/http';
import type { ProfileContent } from '@/shared/api/types';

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

export type ModerationReviewDetail = {
  review: ModerationReview;
  content: ProfileContent;
  handle: string;
  displayName: string;
};

export type ArtifactRevocation = {
  id: string;
  artifactId: string;
  profileId: string;
  revokedBy: string;
  reason: string;
  createdAt: string;
};

export async function getModerationAccess(): Promise<boolean> {
  const res = await fetch('/bff/moderation/access', { cache: 'no-store' });
  if (!res.ok) return false;
  const body = (await res.json()) as { moderator?: boolean };
  return body.moderator === true;
}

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

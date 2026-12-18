import { getCsrf } from '@/shared/api/http';
import type { ProfileContent, ProfileContentResponse } from '@/shared/api/types';

export type AvatarJob = {
  jobId: string;
  status: 'queued' | 'processing' | 'completed' | 'failed';
  assetId: string | null;
  failureReason: string | null;
};

export class VersionConflictError extends Error {
  constructor() {
    super('The content version is stale.');
    this.name = 'VersionConflictError';
  }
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

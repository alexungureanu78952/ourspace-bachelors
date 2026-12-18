import { getCsrf } from './http';
import type { Profile, ProfileContentResponse } from './types';

export async function getMyProfile(): Promise<Profile | null> {
  const res = await fetch('/bff/profiles/me', { cache: 'no-store' });
  if (res.status === 401 || res.status === 404) return null;
  if (!res.ok) throw new Error(`/bff/profiles/me failed: ${res.status}`);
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

export async function getProfileContent(profileId: string): Promise<ProfileContentResponse> {
  const res = await fetch(`/bff/profiles/${profileId}/content`, { cache: 'no-store' });
  if (!res.ok) throw new Error(`Loading profile content failed: ${res.status}`);
  return res.json() as Promise<ProfileContentResponse>;
}

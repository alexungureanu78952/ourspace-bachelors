import { getCsrf } from '@/shared/api/http';
import type { Profile } from '@/shared/api/types';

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

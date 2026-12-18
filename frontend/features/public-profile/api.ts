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

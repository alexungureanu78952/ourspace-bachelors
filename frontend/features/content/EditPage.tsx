'use client';

import { useState, useEffect } from 'react';
import { useRouter } from 'next/navigation';
import { getMyProfile, getProfileContent } from '@/shared/api/profiles';
import type { Profile, ProfileContent } from '@/shared/api/types';
import { useAuth, Shell } from '@/features/account';
import { Spinner } from '@/shared/components/Spinner';
import { ErrorBanner } from '@/shared/components/ErrorBanner';
import { ContentForm } from './ContentForm';

export default function EditPage() {
  const auth = useAuth();
  const router = useRouter();
  const [profile, setProfile] = useState<Profile | null | undefined>(undefined);
  const [loaded, setLoaded] = useState<{ content: ProfileContent; version: number } | null>(null);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    if (auth.kind !== 'ready') return;
    getMyProfile()
      .then(async (p) => {
        setProfile(p);
        if (!p) {
          router.replace('/create');
          return;
        }
        const content = await getProfileContent(p.id);
        setLoaded({ content: content.content, version: content.version });
      })
      .catch(() => {
        setFailed(true);
        setProfile(null);
      });
  }, [auth.kind, router]);

  if (auth.kind === 'loading') return <Spinner />;
  if (auth.kind !== 'ready') return null;
  if (failed) return <ErrorBanner message="Could not load your profile." />;
  if (profile === undefined || (profile && !loaded)) return <Spinner />;
  if (profile === null || !loaded) return null;

  return (
    <Shell user={auth.user}>
      <ContentForm
        profileId={profile.id}
        initial={loaded.content}
        initialVersion={loaded.version}
        onCancel={() => router.push('/profile')}
        onViewPage={() => router.push('/profile')}
        onOpenEditor={() => router.push('/editor')}
      />
    </Shell>
  );
}

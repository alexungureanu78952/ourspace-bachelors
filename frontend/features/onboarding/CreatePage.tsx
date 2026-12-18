'use client';

import { useState, useEffect } from 'react';
import { useRouter } from 'next/navigation';
import { getMyProfile } from '@/shared/api/profiles';
import { useAuth, Shell } from '@/features/account';
import { Spinner } from '@/shared/components/Spinner';
import { CreateForm } from './CreateForm';

export default function CreatePage() {
  const auth = useAuth();
  const router = useRouter();
  const [hasProfile, setHasProfile] = useState<boolean | undefined>(undefined);

  useEffect(() => {
    if (auth.kind !== 'ready') return;
    getMyProfile()
      .then((p) => {
        setHasProfile(p !== null);
        if (p) router.replace('/profile');
      })
      .catch(() => {
        setHasProfile(false);
        router.replace('/');
      });
  }, [auth.kind, router]);

  if (auth.kind === 'loading') return <Spinner />;
  if (auth.kind !== 'ready') return null;
  if (hasProfile === undefined) return <Spinner />;
  if (hasProfile) return null;

  return (
    <Shell user={auth.user}>
      <CreateForm onCreated={() => router.push('/profile')} />
    </Shell>
  );
}

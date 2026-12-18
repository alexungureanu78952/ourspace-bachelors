'use client';

import { useAuth } from '@/features/account';
import { Spinner } from '@/shared/components/Spinner';
import { ProfileDashboard } from './ProfileDashboard';

export default function ProfilePage() {
  const auth = useAuth();
  if (auth.kind === 'loading') return <Spinner />;
  if (auth.kind !== 'ready') return null;
  return <ProfileDashboard user={auth.user} />;
}

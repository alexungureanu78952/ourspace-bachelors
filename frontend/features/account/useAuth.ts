'use client';

import { useEffect, useState } from 'react';
import { getMe, type CurrentUser } from './api';

// ── Auth guard hook ───────────────────────────────────────────────────────────

export type AuthState =
  { kind: 'loading' } | { kind: 'unauthenticated' } | { kind: 'ready'; user: CurrentUser };

export function useAuth(): AuthState {
  const [state, setState] = useState<AuthState>({ kind: 'loading' });

  useEffect(() => {
    getMe()
      .then((user) => {
        if (!user) {
          window.location.replace('/');
        } else {
          setState({ kind: 'ready', user });
        }
      })
      .catch(() => {
        window.location.replace('/');
      });
  }, []);

  return state;
}

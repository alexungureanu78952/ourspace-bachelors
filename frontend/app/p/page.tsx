'use client';

import { useEffect, useState } from 'react';
import Link from 'next/link';
import { getPublicProfile, type PublicProfile } from '../../lib/api';
import { Spinner, ErrorBanner } from '../../components/shared';

export default function PublicProfilePage() {
  const [profile, setProfile] = useState<PublicProfile | null | undefined>(undefined);
  const [error, setError] = useState('');

  useEffect(() => {
    const path = window.location.pathname.replace(/^\/p\/?/, '').replace(/\/$/, '');
    const handle = path || new URLSearchParams(window.location.search).get('handle') || '';
    if (!handle) {
      setProfile(null);
      return;
    }

    getPublicProfile(handle)
      .then((loaded) => {
        setProfile(loaded);
        // Retained usernames redirect to the profile's current canonical address.
        if (loaded && loaded.handle !== handle) {
          window.history.replaceState(null, '', '/p/' + encodeURIComponent(loaded.handle));
        }
      })
      .catch((caught) => {
        setProfile(null);
        setError(caught instanceof Error ? caught.message : 'Could not load this profile.');
      });
  }, []);

  if (profile === undefined) return <Spinner />;

  return (
    <div
      style={{
        minHeight: '100vh',
        background: 'var(--bg)',
        display: 'flex',
        flexDirection: 'column',
      }}
    >
      <header
        style={{
          minHeight: 56,
          borderBottom: '1px solid var(--border)',
          padding: '8px 24px',
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          gap: 12,
          flexWrap: 'wrap',
        }}
      >
        <Link
          href="/"
          style={{
            fontSize: 14,
            fontWeight: 700,
            color: 'var(--accent)',
            letterSpacing: '0.06em',
            textDecoration: 'none',
          }}
        >
          ✦ OurSpace
        </Link>
        {profile && (
          <span style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            {profile.avatarAssetId && (
              <img
                src={`/bff/assets/${profile.avatarAssetId}`}
                alt={profile.displayName}
                style={{
                  width: 32,
                  height: 32,
                  objectFit: 'cover',
                  borderRadius: '50%',
                  border: '1px solid var(--border)',
                }}
              />
            )}
            <span style={{ color: 'var(--text-muted)', fontSize: 13 }}>{profile.displayName}</span>
          </span>
        )}
        <Link href="/" style={{ fontSize: 13 }}>
          Create your own page
        </Link>
      </header>
      <main style={{ flex: 1, display: 'flex', flexDirection: 'column' }}>
        {error && <ErrorBanner message={error} />}
        {profile === null && !error && (
          <div style={{ margin: 'auto', textAlign: 'center', padding: 24 }}>
            <h1 style={{ fontSize: 24, fontWeight: 800 }}>Profile not found</h1>
            <p style={{ color: 'var(--text-muted)', marginTop: 8 }}>
              This page is unpublished or the address is incorrect.
            </p>
          </div>
        )}
        {profile && (
          <iframe
            title={`${profile.displayName} — OurSpace`}
            src={profile.pageUrl}
            sandbox="allow-scripts allow-popups allow-popups-to-escape-sandbox"
            style={{
              width: '100%',
              flex: 1,
              minHeight: 'calc(100vh - 57px)',
              border: 0,
              background: '#fff',
            }}
          />
        )}
      </main>
    </div>
  );
}

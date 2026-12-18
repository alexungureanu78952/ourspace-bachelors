'use client';

import { useEffect, useState } from 'react';
import { useRouter } from 'next/navigation';
import { getMe } from '@/features/account/api';
import { Spinner } from '@/shared/components/Spinner';
import { accentBtn } from '@/shared/components/styles';
import { LanguageSwitcher } from '@/features/account/LanguageSwitcher';
import { ThemeToggle } from '@/features/account/ThemeToggle';
import { useTranslation } from '@/shared/i18n';

export default function HomePage() {
  const router = useRouter();
  const [checking, setChecking] = useState(true);

  useEffect(() => {
    getMe()
      .then((user) => {
        if (user) router.replace('/profile');
        else setChecking(false);
      })
      .catch(() => setChecking(false));
  }, [router]);

  if (checking) return <Spinner />;
  return <Landing />;
}

function Landing() {
  const { t } = useTranslation();
  const l = t.landing;

  return (
    <div className="os-landing">
      <div
        style={{
          position: 'absolute',
          top: 18,
          right: 22,
          display: 'flex',
          alignItems: 'center',
          gap: 8,
          zIndex: 2,
        }}
      >
        <LanguageSwitcher />
        <ThemeToggle />
      </div>
      <div className="os-landing-content">
        <p className="os-eyebrow" style={{ marginBottom: 22 }}>
          {l.eyebrow}
        </p>
        <h1
          style={{
            fontSize: 'clamp(2.4rem, 7vw, 4.1rem)',
            fontWeight: 600,
            lineHeight: 1.05,
            marginBottom: 22,
            maxWidth: 540,
          }}
        >
          {l.headlineL1}
          <br />
          {l.headlineL2}
        </h1>
        <p
          style={{
            fontSize: 17,
            color: 'var(--text-muted)',
            marginBottom: 40,
            maxWidth: 400,
            lineHeight: 1.65,
          }}
        >
          {l.description}
        </p>
        <a href="/bff/login?returnUrl=/" style={accentBtn}>
          {l.signIn}
        </a>
        <p style={{ marginTop: 18, fontSize: 13, color: 'var(--text-muted)' }}>{l.newHere}</p>
      </div>
    </div>
  );
}

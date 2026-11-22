'use client';

import { useEffect, useState } from 'react';
import { useRouter } from 'next/navigation';
import { getMyProfile, getProfileContent, type Profile, type ProfileContent } from '../../lib/api';
import { useAuth, Shell, Spinner, ghostBtn } from '../../components/shared';
import { useTranslation, dateLocaleMap } from '../../lib/i18n';

export default function ProfilePage() {
  const auth = useAuth();
  const router = useRouter();
  const { t, locale } = useTranslation();
  const p = t.profile;
  const [profile, setProfile] = useState<Profile | null | undefined>(undefined);
  const [content, setContent] = useState<ProfileContent | null>(null);

  useEffect(() => {
    if (auth.kind !== 'ready') return;
    getMyProfile()
      .then(async (prof) => {
        setProfile(prof);
        if (!prof) {
          router.replace('/create');
          return;
        }
        const loaded = await getProfileContent(prof.id);
        setContent(loaded.content);
      })
      .catch(() => {
        setProfile(null);
        router.replace('/');
      });
  }, [auth.kind, router]);

  if (auth.kind === 'loading') return <Spinner />;
  if (auth.kind !== 'ready') return null;
  if (profile === undefined) return <Spinner />;
  if (profile === null) return null;

  const createdAt = new Date(profile.createdAt).toLocaleDateString(dateLocaleMap[locale], {
    year: 'numeric',
    month: 'long',
    day: 'numeric',
  });

  return (
    <Shell user={auth.user}>
      <div>
        <div
          style={{
            display: 'flex',
            justifyContent: 'space-between',
            alignItems: 'flex-start',
            marginBottom: 32,
            flexWrap: 'wrap',
            gap: 8,
          }}
        >
          <div>
            <h2 style={{ fontSize: 26, fontWeight: 800 }}>{p.title}</h2>
            <p style={{ color: 'var(--text-muted)', fontSize: 13, marginTop: 4 }}>
              {p.created} {createdAt}
            </p>
          </div>
          <div style={{ display: 'flex', gap: 8 }}>
            <button onClick={() => router.push('/editor')} style={ghostBtn}>
              {t.editor.open}
            </button>
            <button onClick={() => router.push('/design')} style={ghostBtn}>
              {t.design.open}
            </button>
            <button onClick={() => router.push('/edit')} style={ghostBtn}>
              {p.edit}
            </button>
          </div>
        </div>

        <div
          style={{
            background: 'var(--surface)',
            border: '1px solid var(--border)',
            borderRadius: 14,
            padding: '22px 24px',
            display: 'flex',
            flexDirection: 'column',
            gap: 16,
          }}
        >
          <Field label={p.displayName} value={profile.displayName} large />
          {content?.tagline && <Field label={t.edit.tagline} value={content.tagline} />}
          {content?.mood && <Field label={t.edit.mood} value={content.mood} />}
          {profile.bio && <Field label={p.bio} value={profile.bio} />}
          {content?.sections.map((section) => (
            <Field key={section.id} label={section.heading} value={section.body || '—'} />
          ))}
          {content?.lists.map((list) => (
            <Field key={list.id} label={list.title} value={list.items.join(' · ')} />
          ))}
          {content?.facts.map((group) => (
            <div key={group.id}>
              {group.title && (
                <span
                  style={{
                    fontSize: 11,
                    fontWeight: 600,
                    letterSpacing: '0.1em',
                    textTransform: 'uppercase',
                    color: 'var(--text-muted)',
                  }}
                >
                  {group.title}
                </span>
              )}
              <dl style={{ marginTop: 6, display: 'grid', gap: 6 }}>
                {group.items.map((item, index) => (
                  <div key={index} style={{ display: 'flex', gap: 10 }}>
                    <dt style={{ fontSize: 13, color: 'var(--text-muted)', minWidth: 90 }}>
                      {item.label}
                    </dt>
                    <dd style={{ margin: 0, fontSize: 15 }}>{item.value}</dd>
                  </div>
                ))}
              </dl>
            </div>
          ))}
        </div>
      </div>
    </Shell>
  );
}

function Field({ label, value, large }: { label: string; value: string; large?: boolean }) {
  return (
    <div>
      <span
        style={{
          fontSize: 11,
          fontWeight: 600,
          letterSpacing: '0.1em',
          textTransform: 'uppercase',
          color: 'var(--text-muted)',
        }}
      >
        {label}
      </span>
      <p
        style={{
          marginTop: 5,
          fontSize: large ? 20 : 15,
          fontWeight: large ? 700 : 400,
          color: 'var(--text)',
          lineHeight: 1.55,
          whiteSpace: 'pre-wrap',
        }}
      >
        {value}
      </p>
    </div>
  );
}

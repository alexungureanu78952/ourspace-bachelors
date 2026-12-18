'use client';

import { assetUrl } from '@/shared/api/assets';
import type { Profile, ProfileContent } from '@/shared/api/types';
import { accentBtn, ghostBtn } from '@/shared/components/styles';
import { useTranslation } from '@/shared/i18n';

export function ProfileHeader({
  profile,
  content,
  publicPage,
  createdAt,
  onEditContent,
  onOpenEditor,
}: {
  profile: Profile;
  content: ProfileContent;
  publicPage: boolean;
  createdAt: string;
  onEditContent: () => void;
  onOpenEditor: () => void;
}) {
  const { t } = useTranslation();
  const p = t.profile;
  return (
    <header
      style={{
        display: 'flex',
        justifyContent: 'space-between',
        alignItems: 'flex-start',
        gap: 16,
        flexWrap: 'wrap',
      }}
    >
      <div style={{ display: 'flex', gap: 14, alignItems: 'center' }}>
        {content.avatar && (
          <img
            src={assetUrl(content.avatar.assetId)}
            alt={content.avatar.alt}
            style={{
              width: 64,
              height: 64,
              objectFit: 'cover',
              borderRadius: '50%',
              border: '1px solid var(--border)',
            }}
          />
        )}
        <div>
          <h1 style={{ fontSize: 28, fontWeight: 800 }}>{p.yourPage}</h1>
          <p style={{ color: 'var(--text-muted)', fontSize: 13, marginTop: 4 }}>
            {profile.displayName}
            {content.tagline ? ' · ' + content.tagline : ''} · {p.created} {createdAt} ·{' '}
            {publicPage ? (
              <a href={`/p/${encodeURIComponent(profile.handle)}`} target="_blank" rel="noreferrer">
                {profile.handle}
              </a>
            ) : (
              <span title={p.notPublished}>{profile.handle}</span>
            )}
          </p>
        </div>
      </div>
      <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
        <button onClick={onEditContent} style={ghostBtn}>
          {p.editContent}
        </button>
        <button onClick={onOpenEditor} style={accentBtn}>
          {p.openEditor}
        </button>
      </div>
    </header>
  );
}

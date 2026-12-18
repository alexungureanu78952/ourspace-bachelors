'use client';

import { assetUrl } from '@/shared/api/assets';
import type { ProfileSummary } from './api';
import { avatar, avatarFallback, handleText, metaText, name, person, personText } from './styles';

export function PersonLine({
  profile,
  unknownLabel,
  meta,
}: {
  profile?: ProfileSummary;
  unknownLabel: string;
  meta?: string;
}) {
  const displayName = profile?.displayName ?? unknownLabel;
  const initial = displayName.trim().charAt(0).toUpperCase() || '?';
  return (
    <div style={person}>
      {profile?.avatarAssetId ? (
        <img src={assetUrl(profile.avatarAssetId)} alt="" style={avatar} />
      ) : (
        <span style={avatarFallback} aria-hidden="true">
          {initial}
        </span>
      )}
      <div style={personText}>
        <strong style={name}>{displayName}</strong>
        {profile && <span style={handleText}>@{profile.handle}</span>}
        {meta && <span style={metaText}>{meta}</span>}
      </div>
    </div>
  );
}

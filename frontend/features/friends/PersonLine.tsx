'use client';

import Link from 'next/link';
import { assetUrl } from '@/shared/api/assets';
import type { ProfileSummary } from './api';
import {
  avatar,
  avatarFallback,
  handleText,
  metaText,
  name,
  person,
  personLink,
  personText,
} from './styles';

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
        {profile ? (
          <Link
            href={`/p/${encodeURIComponent(profile.handle)}`}
            className="os-person-link"
            style={personLink}
          >
            <strong style={name}>{displayName}</strong>
            <span style={handleText}>@{profile.handle}</span>
          </Link>
        ) : (
          <strong style={name}>{displayName}</strong>
        )}
        {meta && <span style={metaText}>{meta}</span>}
      </div>
    </div>
  );
}

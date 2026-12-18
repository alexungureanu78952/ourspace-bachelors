'use client';

import type { ProfileContent } from '@/shared/api/types';

export function ReviewContentPreview({ content }: { content: ProfileContent }) {
  return (
    <div style={{ display: 'grid', gap: 10, marginTop: 12, fontSize: 14 }}>
      {content.avatar && (
        <div style={{ display: 'flex', gap: 10, alignItems: 'center' }}>
          <img
            src={`/bff/assets/${content.avatar.assetId}`}
            alt={content.avatar.alt}
            style={{
              width: 80,
              height: 80,
              objectFit: 'cover',
              borderRadius: 12,
              border: '1px solid var(--border)',
            }}
          />
          <span style={{ color: 'var(--text-muted)', fontSize: 12 }}>
            Alt: {content.avatar.alt}
          </span>
        </div>
      )}
      {content.tagline && <p>{content.tagline}</p>}
      {content.bio && <p style={{ lineHeight: 1.55 }}>{content.bio}</p>}
      {content.sections.map((section) => (
        <div key={section.id}>
          <strong>{section.heading}</strong>
          <p style={{ color: 'var(--text-muted)' }}>{section.body}</p>
        </div>
      ))}
      {content.lists.map((list) => (
        <div key={list.id}>
          <strong>{list.title}</strong>
          <p style={{ color: 'var(--text-muted)' }}>{list.items.join(' · ')}</p>
        </div>
      ))}
      {content.facts.map((facts) => (
        <div key={facts.id}>
          {facts.items.map((item, index) => (
            <p key={index} style={{ color: 'var(--text-muted)' }}>
              {item.label}: {item.value}
            </p>
          ))}
        </div>
      ))}
      {(content.links ?? []).length > 0 && (
        <div>
          <strong>Links</strong>
          {content.links.map((link) => (
            <p key={link.id} style={{ color: 'var(--text-muted)', overflowWrap: 'anywhere' }}>
              {link.label}: {link.url}
            </p>
          ))}
        </div>
      )}
    </div>
  );
}

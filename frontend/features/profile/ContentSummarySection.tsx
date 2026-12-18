'use client';

import type { ProfileContent } from '@/shared/api/types';
import { ghostBtn, input, label } from '@/shared/components/styles';
import { useTranslation } from '@/shared/i18n';
import { heading, panel } from './styles';

export function ContentSummarySection({
  content,
  handleDraft,
  onHandleDraftChange,
  handleSaving,
  onSaveHandle,
  onEditContent,
  onRebuild,
  busy,
}: {
  content: ProfileContent;
  handleDraft: string;
  onHandleDraftChange: (value: string) => void;
  handleSaving: boolean;
  onSaveHandle: () => void;
  onEditContent: () => void;
  onRebuild: () => void;
  busy: boolean;
}) {
  const { t } = useTranslation();
  const p = t.profile;
  const e = t.edit;
  return (
    <section style={panel}>
      <h2 style={heading}>{p.editContent}</h2>
      <form
        onSubmit={(event) => {
          event.preventDefault();
          onSaveHandle();
        }}
        style={{ display: 'flex', gap: 8, alignItems: 'flex-end', marginBottom: 12 }}
      >
        <div style={{ flex: 1, minWidth: 0 }}>
          <label htmlFor="public-handle" style={label}>
            {p.publicAddress}
          </label>
          <input
            id="public-handle"
            value={handleDraft}
            onChange={(event) => onHandleDraftChange(event.target.value.toLowerCase())}
            maxLength={30}
            pattern="[a-z0-9](?:[a-z0-9-]{1,28}[a-z0-9])?"
            style={input}
          />
        </div>
        <button type="submit" disabled={handleSaving} style={ghostBtn}>
          {p.saveHandle}
        </button>
      </form>
      <p style={{ color: 'var(--text-muted)', fontSize: 12, marginBottom: 12 }}>
        {p.handleAliasHint}
      </p>
      {content.tagline && (
        <p style={{ fontSize: 15, fontWeight: 600, marginBottom: 4 }}>{content.tagline}</p>
      )}
      {content.mood && (
        <p style={{ color: 'var(--text-muted)', fontSize: 13, marginBottom: 8 }}>
          {e.mood}: {content.mood}
        </p>
      )}
      {content.bio && (
        <p
          style={{
            color: 'var(--text-muted)',
            fontSize: 14,
            lineHeight: 1.55,
            marginBottom: 10,
          }}
        >
          {content.bio.length > 180 ? content.bio.slice(0, 177) + '…' : content.bio}
        </p>
      )}
      {content.sections.length === 0 &&
      content.lists.length === 0 &&
      content.facts.length === 0 &&
      content.links.length === 0 ? (
        <p style={{ color: 'var(--text-muted)', fontSize: 13, lineHeight: 1.5 }}>{p.noContent}</p>
      ) : (
        <div style={{ display: 'grid', gap: 10, marginTop: 8 }}>
          {content.sections.length > 0 && (
            <ContentGroup
              label={e.sections}
              values={content.sections.map((section) => section.heading)}
            />
          )}
          {content.lists.length > 0 && (
            <ContentGroup label={e.lists} values={content.lists.map((list) => list.title)} />
          )}
          {content.facts.length > 0 && (
            <ContentGroup
              label={e.facts}
              values={content.facts.map((facts) => facts.items[0]?.label || facts.id)}
            />
          )}
          {content.links.length > 0 && (
            <ContentGroup label={e.links} values={content.links.map((link) => link.label)} />
          )}
        </div>
      )}
      <div style={{ display: 'flex', gap: 8, marginTop: 14, flexWrap: 'wrap' }}>
        <button onClick={onEditContent} style={ghostBtn}>
          {p.editContent}
        </button>
        <button onClick={onRebuild} disabled={busy} style={ghostBtn}>
          {p.rebuild}
        </button>
      </div>
    </section>
  );
}

function ContentGroup({ label, values }: { label: string; values: string[] }) {
  return (
    <div>
      <span
        style={{
          fontSize: 11,
          fontWeight: 600,
          letterSpacing: '0.08em',
          textTransform: 'uppercase',
          color: 'var(--text-muted)',
        }}
      >
        {label}
      </span>
      <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap', marginTop: 6 }}>
        {values.map((value) => (
          <span
            key={value}
            style={{
              fontSize: 12,
              padding: '4px 9px',
              borderRadius: 999,
              background: 'var(--surface-2)',
              border: '1px solid var(--border)',
            }}
          >
            {value}
          </span>
        ))}
      </div>
    </div>
  );
}

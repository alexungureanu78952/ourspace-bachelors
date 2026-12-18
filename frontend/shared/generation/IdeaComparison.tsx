'use client';

import { useEffect, useMemo, useState } from 'react';
import type { ProfileContent } from '@/shared/api/types';
import { useTranslation } from '@/shared/i18n';
import { compileDocument } from '../../../runtime/document/src/compile.js';
import { documentSchema } from '../../../runtime/document/src/schema.js';
import type { ProfileDocument } from '../../../runtime/document/src/schema.js';
import { renderProfile } from '../../../runtime/renderer/src/render.js';
import { accentBtn, ghostBtn } from '@/shared/components/styles';

interface Idea {
  json: string;
  document: ProfileDocument;
}

export function IdeaComparison({
  alternatives,
  content,
  busy = false,
  onChoose,
}: {
  alternatives: string[];
  content: ProfileContent;
  busy?: boolean;
  onChoose: (json: string, index: number) => void;
}) {
  const { t } = useTranslation();
  const [index, setIndex] = useState(0);

  const ideas = useMemo<Idea[]>(() => {
    const parsed: Idea[] = [];
    for (const json of alternatives) {
      try {
        const result = documentSchema.safeParse(JSON.parse(json));
        if (result.success) parsed.push({ json, document: result.data });
      } catch {
        // Ignore an unusable candidate; the others are still worth comparing.
      }
    }
    return parsed;
  }, [alternatives]);

  useEffect(() => {
    setIndex(0);
  }, [alternatives]);

  useEffect(() => {
    if (index >= ideas.length && ideas.length > 0) setIndex(0);
  }, [ideas.length, index]);

  const active = ideas[index];
  const compiled = useMemo(() => {
    if (!active) return null;
    try {
      return compileDocument(active.document);
    } catch {
      return null;
    }
  }, [active]);
  const preview = useMemo(
    () => (compiled ? renderProfile(compiled.tree, content, '/bff') : null),
    [compiled, content],
  );
  const previewCss = useMemo(
    () => (compiled ? compiled.css.replace(/html,\s*body\s*\{[^{}]*\}\s*/g, '') : ''),
    [compiled],
  );

  if (ideas.length < 2) return null;

  return (
    <div>
      <h3 style={{ fontSize: 15, fontWeight: 700 }}>{t.generation.compareTitle}</h3>
      <p style={{ fontSize: 12, color: 'var(--text-muted)', margin: '4px 0 10px' }}>
        {t.generation.compareHint}
      </p>
      <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap', marginBottom: 10 }}>
        {ideas.map((_, item) => {
          const selected = item === index;
          return (
            <button
              key={item}
              type="button"
              aria-pressed={selected}
              onClick={() => setIndex(item)}
              style={{
                ...ghostBtn,
                fontSize: 12,
                fontWeight: selected ? 700 : 500,
                color: selected ? 'var(--accent)' : 'var(--text-muted)',
                borderColor: selected ? 'var(--accent)' : 'var(--border)',
                background: selected ? 'var(--accent-soft)' : 'transparent',
              }}
            >
              {t.generation.idea} {item + 1}
              {item === 0 ? ` · ${t.generation.bestMatch}` : ''}
            </button>
          );
        })}
      </div>
      {active && compiled && preview ? (
        <>
          <style>{previewCss}</style>
          <div
            style={{
              background: active.document.theme.palette.background,
              border: '1px solid var(--border)',
              borderRadius: 10,
              overflow: 'auto',
              maxHeight: 420,
            }}
          >
            {preview}
          </div>
        </>
      ) : (
        <p style={{ fontSize: 13, color: 'var(--text-muted)' }}>{t.generation.compareHint}</p>
      )}
      <div style={{ marginTop: 10 }}>
        <button
          type="button"
          disabled={busy || !active}
          onClick={() => active && onChoose(active.json, index)}
          style={accentBtn}
        >
          {busy ? t.design.saving : t.generation.useIdea}
        </button>
      </div>
    </div>
  );
}

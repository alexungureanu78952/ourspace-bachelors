'use client';

import type { ProfileComponent, ProfileDocument } from '../../../runtime/document/src/schema.js';
import type { ProfileContent } from '@/shared/api/types';
import { useTranslation } from '@/shared/i18n';
import { componentSummary, type Region } from './model';
import { card, tiny } from './styles';

export function RegionList({
  region,
  document,
  content,
  selected,
  drag,
  setDrag,
  onSelect,
  onMove,
  onRemove,
  showAside,
}: {
  region: Region;
  document: ProfileDocument;
  content: ProfileContent;
  selected: { region: Region; index: number } | null;
  drag: { region: Region; index: number } | null;
  setDrag: (value: { region: Region; index: number } | null) => void;
  onSelect: (region: Region, index: number) => void;
  onMove: (region: Region, index: number, delta: number, to?: Region) => void;
  onRemove: (region: Region, index: number) => void;
  showAside: boolean;
}) {
  const { t } = useTranslation();
  const e = t.editor;
  const list =
    region === 'main' ? document.layout.regions.main : (document.layout.regions.aside ?? []);
  return (
    <section aria-label={region === 'main' ? e.main : e.aside} style={{ marginTop: 14 }}>
      <h4 style={{ fontSize: 13, fontWeight: 700, marginBottom: 8 }}>
        {region === 'main' ? e.main : e.aside}
      </h4>
      {list.length === 0 && <p style={{ color: 'var(--text-muted)', fontSize: 13 }}>{e.empty}</p>}
      <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
        {list.map((component: ProfileComponent, index: number) => {
          const isSelected = selected?.region === region && selected.index === index;
          return (
            <div
              key={component.id}
              draggable
              onDragStart={() => setDrag({ region, index })}
              onDragOver={(event) => event.preventDefault()}
              onDrop={() => {
                if (drag && drag.region === region && drag.index !== index)
                  onMove(region, drag.index, index - drag.index);
                setDrag(null);
              }}
              style={{
                ...card,
                borderColor: isSelected ? 'var(--accent)' : 'var(--border)',
                boxShadow: isSelected ? '0 0 0 1px var(--accent)' : 'none',
              }}
            >
              <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
                <button
                  type="button"
                  onClick={() => onSelect(region, index)}
                  style={{
                    flex: 1,
                    minWidth: 0,
                    textAlign: 'left',
                    background: 'none',
                    border: 0,
                    color: 'var(--text)',
                    cursor: 'pointer',
                  }}
                >
                  <strong style={{ fontSize: 13 }}>{e.componentTypes[component.type]}</strong>
                  <span
                    style={{
                      display: 'block',
                      color: 'var(--text-muted)',
                      fontSize: 12,
                      overflow: 'hidden',
                      textOverflow: 'ellipsis',
                      whiteSpace: 'nowrap',
                    }}
                  >
                    {componentSummary(component, content)}
                  </span>
                </button>
                <button
                  style={tiny}
                  aria-label={e.moveUp}
                  onClick={() => onMove(region, index, -1)}
                >
                  ↑
                </button>
                <button
                  style={tiny}
                  aria-label={e.moveDown}
                  onClick={() => onMove(region, index, 1)}
                >
                  ↓
                </button>
                {showAside && (
                  <button
                    style={tiny}
                    aria-label={region === 'main' ? e.toAside : e.toMain}
                    onClick={() => onMove(region, index, 0, region === 'main' ? 'aside' : 'main')}
                  >
                    {region === 'main' ? '→' : '←'}
                  </button>
                )}
                <button
                  style={{ ...tiny, color: 'var(--error-text)' }}
                  aria-label={e.remove}
                  onClick={() => onRemove(region, index)}
                >
                  ×
                </button>
              </div>
            </div>
          );
        })}
      </div>
    </section>
  );
}

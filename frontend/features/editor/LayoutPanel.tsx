'use client';

import { SOCIAL_SLOTS } from '../../../runtime/document/src/catalog.js';
import type { ProfileDocument } from '../../../runtime/document/src/schema.js';
import type { ProfileContent } from '@/shared/api/types';
import { useTranslation } from '@/shared/i18n';
import { COMPONENT_TYPES, UNIQUE_TYPES, type ComponentType, type Region } from './model';
import { heading, hint, socialSlot, tiny } from './styles';
import { RegionList } from './RegionList';

export function LayoutPanel({
  document,
  content,
  selected,
  drag,
  setDrag,
  onSelect,
  onAdd,
  onMove,
  onRemove,
}: {
  document: ProfileDocument;
  content: ProfileContent;
  selected: { region: Region; index: number } | null;
  drag: { region: Region; index: number } | null;
  setDrag: (value: { region: Region; index: number } | null) => void;
  onSelect: (region: Region, index: number) => void;
  onAdd: (type: ComponentType) => void;
  onMove: (region: Region, index: number, delta: number, to?: Region) => void;
  onRemove: (region: Region, index: number) => void;
}) {
  const { t } = useTranslation();
  const e = t.editor;
  const all = [...document.layout.regions.main, ...(document.layout.regions.aside ?? [])];
  return (
    <div>
      <p style={hint}>{e.layoutHint}</p>
      <h3 style={heading}>{e.addComponent}</h3>
      <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap', marginBottom: 16 }}>
        {COMPONENT_TYPES.map((type) => (
          <button
            key={type}
            style={tiny}
            onClick={() => onAdd(type)}
            disabled={
              (UNIQUE_TYPES.has(type) && all.some((c) => c.type === type)) ||
              (type === 'section' && content.sections.length === 0) ||
              (type === 'sections' && content.sections.length === 0) ||
              (type === 'list' && content.lists.length === 0) ||
              (type === 'facts' && content.facts.length === 0) ||
              (type === 'links' && content.links.length === 0)
            }
          >
            + {e.componentTypes[type]}
          </button>
        ))}
      </div>
      <RegionList
        region="main"
        document={document}
        content={content}
        selected={selected}
        drag={drag}
        setDrag={setDrag}
        onSelect={onSelect}
        onMove={onMove}
        onRemove={onRemove}
        showAside={document.layout.kind !== 'single'}
      />
      {document.layout.kind !== 'single' && (
        <RegionList
          region="aside"
          document={document}
          content={content}
          selected={selected}
          drag={drag}
          setDrag={setDrag}
          onSelect={onSelect}
          onMove={onMove}
          onRemove={onRemove}
          showAside
        />
      )}
      <div
        style={{
          marginTop: 18,
          paddingTop: 14,
          borderTop: '1px solid var(--border)',
        }}
      >
        <h4 style={{ fontSize: 13, fontWeight: 700, marginBottom: 4 }}>{e.socialWidgets}</h4>
        <p style={hint}>{e.socialWidgetsHint}</p>
        <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
          {SOCIAL_SLOTS.map((slot) => (
            <span key={slot} style={socialSlot}>
              {e.socialSlotNames[slot]}
            </span>
          ))}
        </div>
      </div>
    </div>
  );
}

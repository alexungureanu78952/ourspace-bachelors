'use client';

import type { ProfileComponent, ProfileDocument } from '../../../runtime/document/src/schema.js';
import type { ProfileContent } from '@/shared/api/types';
import { useTranslation } from '@/shared/i18n';
import { Choice, ContentChoice, Field } from './controls';
import type { Region } from './model';
import { heading, hint, tiny, two } from './styles';

export function ComponentInspector({
  document,
  content,
  selected,
  onPatch,
  onRemove,
}: {
  document: ProfileDocument;
  content: ProfileContent;
  selected: { region: Region; index: number } | null;
  onPatch: (patch: Partial<ProfileComponent>) => void;
  onRemove: () => void;
}) {
  const { t } = useTranslation();
  const e = t.editor;
  if (!selected) return <p style={hint}>{e.selectComponent}</p>;
  const list =
    selected.region === 'main'
      ? document.layout.regions.main
      : (document.layout.regions.aside ?? []);
  const component = list[selected.index];
  if (!component) return <p style={hint}>{e.selectComponent}</p>;
  return (
    <div>
      <div
        style={{
          display: 'flex',
          justifyContent: 'space-between',
          alignItems: 'center',
          gap: 8,
          marginBottom: 10,
        }}
      >
        <h3 style={{ ...heading, marginBottom: 0 }}>
          {e.editComponent}: {e.componentTypes[component.type]}
        </h3>
        <button style={{ ...tiny, color: 'var(--error-text)' }} onClick={onRemove}>
          {e.remove}
        </button>
      </div>

      <div style={two}>
        <Choice
          label={e.surface}
          value={component.style?.surface ?? 'plain'}
          options={['plain', 'card', 'outlined', 'accent']}
          optionLabel={(option) => e.surfaces[option as keyof typeof e.surfaces]}
          onChange={(value) => onPatch({ style: { ...component.style, surface: value as never } })}
        />
        <Choice
          label={e.align}
          value={component.style?.align ?? 'start'}
          options={['start', 'center', 'end']}
          optionLabel={(option) => e.aligns[option as keyof typeof e.aligns]}
          onChange={(value) => onPatch({ style: { ...component.style, align: value as never } })}
        />
        <Choice
          label={e.width}
          value={component.style?.width ?? 'normal'}
          options={['narrow', 'normal', 'wide']}
          optionLabel={(option) => e.widths[option as keyof typeof e.widths]}
          onChange={(value) => onPatch({ style: { ...component.style, width: value as never } })}
        />
      </div>

      {(component.type === 'about' || component.type === 'links') && (
        <Field
          label={e.heading}
          value={component.heading ?? ''}
          onChange={(value) => onPatch({ heading: value })}
        />
      )}
      {component.type === 'header' && (
        <>
          <div style={{ display: 'flex', gap: 14, flexWrap: 'wrap', fontSize: 13, marginTop: 10 }}>
            <label>
              <input
                type="checkbox"
                checked={component.showTagline}
                onChange={(event) => onPatch({ showTagline: event.target.checked })}
              />{' '}
              {e.showTagline}
            </label>
            <label>
              <input
                type="checkbox"
                checked={component.showMood}
                onChange={(event) => onPatch({ showMood: event.target.checked })}
              />{' '}
              {e.showMood}
            </label>
          </div>
          <Choice
            label={e.avatar}
            value={component.avatar}
            options={['none', 'circle', 'rounded', 'square']}
            optionLabel={(option) => e.avatars[option as keyof typeof e.avatars]}
            onChange={(value) => onPatch({ avatar: value as never })}
          />
        </>
      )}
      {'contentId' in component && (
        <ContentChoice
          label={e.contentItem}
          type={
            component.type === 'section' ? 'section' : component.type === 'list' ? 'list' : 'facts'
          }
          value={component.contentId}
          content={content}
          onChange={(value) => onPatch({ contentId: value })}
        />
      )}
      {component.type === 'section' && (
        <Choice
          label={e.variant}
          value={component.variant}
          options={['plain', 'quote', 'highlight']}
          optionLabel={(option) => e.variants[option as keyof typeof e.variants]}
          onChange={(value) => onPatch({ variant: value as never })}
        />
      )}
      {component.type === 'sections' && (
        <>
          <Choice
            label={e.variant}
            value={component.variant}
            options={['plain', 'quote', 'highlight']}
            optionLabel={(option) => e.variants[option as keyof typeof e.variants]}
            onChange={(value) => onPatch({ variant: value as never })}
          />
          <Choice
            label={e.columns}
            value={component.columns}
            options={['1', 'auto']}
            optionLabel={(option) => e.columnOptions[option as keyof typeof e.columnOptions]}
            onChange={(value) => onPatch({ columns: value as never })}
          />
        </>
      )}
      {component.type === 'list' && (
        <Choice
          label={e.presentation}
          value={component.presentation}
          options={['bullets', 'numbered', 'chips']}
          optionLabel={(option) => e.listPresentations[option as keyof typeof e.listPresentations]}
          onChange={(value) => onPatch({ presentation: value as never })}
        />
      )}
      {component.type === 'facts' && (
        <Choice
          label={e.presentation}
          value={component.presentation}
          options={['rows', 'grid']}
          optionLabel={(option) =>
            e.factsPresentations[option as keyof typeof e.factsPresentations]
          }
          onChange={(value) => onPatch({ presentation: value as never })}
        />
      )}
      {component.type === 'links' && (
        <Choice
          label={e.presentation}
          value={component.presentation}
          options={['buttons', 'list']}
          optionLabel={(option) =>
            e.linksPresentations[option as keyof typeof e.linksPresentations]
          }
          onChange={(value) => onPatch({ presentation: value as never })}
        />
      )}
      {component.type === 'divider' && (
        <Choice
          label={e.divider}
          value={component.divider}
          options={['line', 'space', 'dots']}
          optionLabel={(option) => e.dividers[option as keyof typeof e.dividers]}
          onChange={(value) => onPatch({ divider: value as never })}
        />
      )}
    </div>
  );
}

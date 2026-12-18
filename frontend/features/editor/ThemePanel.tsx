'use client';

import type { ProfileDocument, Theme } from '../../../runtime/document/src/schema.js';
import { input, label } from '@/shared/components/styles';
import { useTranslation } from '@/shared/i18n';
import { heading, hint } from './styles';
import { ThemeBackgroundControls } from './ThemeBackgroundControls';
import { ThemeTypographyControls } from './ThemeTypographyControls';

export function ThemePanel({
  document,
  update,
  changeTheme,
}: {
  document: ProfileDocument;
  update: (next: ProfileDocument) => void;
  changeTheme: (patch: Partial<Theme>) => void;
}) {
  const { t } = useTranslation();
  const e = t.editor;
  return (
    <>
      <h3 style={heading}>{e.theme}</h3>
      <p style={hint}>{e.liveHint}</p>
      <label style={label}>{e.layout}</label>
      <select
        aria-label={e.layout}
        value={document.layout.kind}
        onChange={(event) => {
          const kind = event.target.value as ProfileDocument['layout']['kind'];
          const aside = document.layout.regions.aside ?? [];
          update({
            ...document,
            layout: {
              ...document.layout,
              kind,
              regions:
                kind === 'single'
                  ? { main: [...document.layout.regions.main, ...aside] }
                  : { main: document.layout.regions.main, aside },
            },
          });
        }}
        style={input}
      >
        {(['single', 'two-column', 'sidebar-left', 'sidebar-right'] as const).map((kind) => (
          <option key={kind} value={kind}>
            {e.layouts[kind]}
          </option>
        ))}
      </select>

      <ThemeBackgroundControls document={document} changeTheme={changeTheme} />
      <ThemeTypographyControls document={document} changeTheme={changeTheme} />
    </>
  );
}

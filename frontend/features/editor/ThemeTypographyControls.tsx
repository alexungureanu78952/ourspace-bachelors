'use client';

import { FONT_CATALOG, FONT_IDS, type FontId } from '../../../runtime/document/src/catalog.js';
import type { ProfileDocument, Theme } from '../../../runtime/document/src/schema.js';
import { useTranslation } from '@/shared/i18n';
import { Choice } from './controls';
import { two } from './styles';

export function ThemeTypographyControls({
  document,
  changeTheme,
}: {
  document: ProfileDocument;
  changeTheme: (patch: Partial<Theme>) => void;
}) {
  const { t } = useTranslation();
  const e = t.editor;
  return (
    <div style={two}>
      <Choice
        label={e.headingFont}
        value={document.theme.typography.headingFont}
        options={FONT_IDS}
        optionLabel={(option) => FONT_CATALOG[option as FontId].name}
        onChange={(value) =>
          changeTheme({
            typography: {
              ...document.theme.typography,
              headingFont: value as Theme['typography']['headingFont'],
            },
          })
        }
      />
      <Choice
        label={e.bodyFont}
        value={document.theme.typography.bodyFont}
        options={FONT_IDS}
        optionLabel={(option) => FONT_CATALOG[option as FontId].name}
        onChange={(value) =>
          changeTheme({
            typography: {
              ...document.theme.typography,
              bodyFont: value as Theme['typography']['bodyFont'],
            },
          })
        }
      />
      <Choice
        label={e.scale}
        value={document.theme.typography.scale}
        options={['compact', 'normal', 'large']}
        optionLabel={(option) => e.scales[option as keyof typeof e.scales]}
        onChange={(value) =>
          changeTheme({
            typography: {
              ...document.theme.typography,
              scale: value as Theme['typography']['scale'],
            },
          })
        }
      />
      <Choice
        label={e.headingWeight}
        value={String(document.theme.typography.headingWeight)}
        options={['400', '600', '700', '800']}
        onChange={(value) =>
          changeTheme({
            typography: {
              ...document.theme.typography,
              headingWeight: Number(value) as Theme['typography']['headingWeight'],
            },
          })
        }
      />
      <Choice
        label={e.headingCase}
        value={document.theme.typography.headingCase}
        options={['normal', 'uppercase']}
        optionLabel={(option) => e.headingCases[option as keyof typeof e.headingCases]}
        onChange={(value) =>
          changeTheme({
            typography: {
              ...document.theme.typography,
              headingCase: value as Theme['typography']['headingCase'],
            },
          })
        }
      />
      <Choice
        label={e.letterSpacing}
        value={document.theme.typography.letterSpacing}
        options={['tight', 'normal', 'wide']}
        optionLabel={(option) => e.letterSpacings[option as keyof typeof e.letterSpacings]}
        onChange={(value) =>
          changeTheme({
            typography: {
              ...document.theme.typography,
              letterSpacing: value as Theme['typography']['letterSpacing'],
            },
          })
        }
      />
      <Choice
        label={e.spacing}
        value={document.theme.spacing}
        options={['compact', 'normal', 'relaxed']}
        optionLabel={(option) => e.spacings[option as keyof typeof e.spacings]}
        onChange={(value) => changeTheme({ spacing: value as Theme['spacing'] })}
      />
      <Choice
        label={e.shadow}
        value={document.theme.shadow}
        options={['none', 'soft', 'strong']}
        optionLabel={(option) => e.shadows[option as keyof typeof e.shadows]}
        onChange={(value) => changeTheme({ shadow: value as Theme['shadow'] })}
      />
      <Choice
        label={e.hover}
        value={document.theme.hover}
        options={['none', 'lift', 'accent']}
        optionLabel={(option) => e.hovers[option as keyof typeof e.hovers]}
        onChange={(value) => changeTheme({ hover: value as Theme['hover'] })}
      />
      <Choice
        label={e.radius}
        value={String(document.theme.shape.radius)}
        options={['0', '4', '8', '12', '16', '24']}
        onChange={(value) =>
          changeTheme({
            shape: {
              ...document.theme.shape,
              radius: Number(value) as Theme['shape']['radius'],
            },
          })
        }
      />
      <Choice
        label={e.borderWidth}
        value={String(document.theme.shape.borderWidth)}
        options={['0', '1', '2', '4']}
        onChange={(value) =>
          changeTheme({
            shape: {
              ...document.theme.shape,
              borderWidth: Number(value) as Theme['shape']['borderWidth'],
            },
          })
        }
      />
      <Choice
        label={e.borderStyle}
        value={document.theme.shape.borderStyle}
        options={['solid', 'dashed', 'dotted', 'double']}
        optionLabel={(option) => e.borderStyles[option as keyof typeof e.borderStyles]}
        onChange={(value) =>
          changeTheme({
            shape: {
              ...document.theme.shape,
              borderStyle: value as Theme['shape']['borderStyle'],
            },
          })
        }
      />
    </div>
  );
}

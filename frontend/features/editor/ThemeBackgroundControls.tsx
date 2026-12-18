'use client';

import {
  BACKGROUND_KINDS,
  BACKGROUND_PATTERNS,
  PATTERN_SCALES,
  type BackgroundPattern,
  type PatternScale,
} from '../../../runtime/document/src/catalog.js';
import type { ProfileDocument, Theme } from '../../../runtime/document/src/schema.js';
import { input, label } from '@/shared/components/styles';
import { useTranslation } from '@/shared/i18n';
import { two } from './styles';

export function ThemeBackgroundControls({
  document,
  changeTheme,
}: {
  document: ProfileDocument;
  changeTheme: (patch: Partial<Theme>) => void;
}) {
  const { t } = useTranslation();
  const e = t.editor;
  const patternBackground =
    document.theme.background.kind === 'pattern' ? document.theme.background : null;
  return (
    <>
      <label style={{ ...label, marginTop: 12 }}>{e.palette}</label>
      {(Object.keys(document.theme.palette) as (keyof Theme['palette'])[]).map((key) => (
        <div key={key} style={{ display: 'flex', alignItems: 'center', gap: 8, marginTop: 6 }}>
          <input
            aria-label={`${e.palette}: ${e.paletteLabels[key]}`}
            type="color"
            value={document.theme.palette[key]}
            onChange={(event) =>
              changeTheme({
                palette: { ...document.theme.palette, [key]: event.target.value },
              })
            }
            style={{ width: 34, height: 28, border: 0, background: 'none' }}
          />
          <span style={{ fontSize: 12 }}>{e.paletteLabels[key]}</span>
        </div>
      ))}

      <label style={{ ...label, marginTop: 12 }}>{e.backgroundKind}</label>
      <select
        aria-label={e.backgroundKind}
        value={document.theme.background.kind}
        onChange={(event) => {
          const kind = event.target.value as Theme['background']['kind'];
          changeTheme({
            background:
              kind === 'solid'
                ? { kind: 'solid' }
                : kind === 'linear'
                  ? {
                      kind: 'linear',
                      angle: 135,
                      stops: [
                        { color: document.theme.palette.background, at: 0 },
                        { color: document.theme.palette.surface, at: 100 },
                      ],
                    }
                  : kind === 'radial'
                    ? {
                        kind: 'radial',
                        stops: [
                          { color: document.theme.palette.background, at: 0 },
                          { color: document.theme.palette.surface, at: 100 },
                        ],
                      }
                    : {
                        kind: 'pattern',
                        pattern: 'dots',
                        ink: document.theme.palette.accent,
                        scale: 'medium',
                      },
          });
        }}
        style={input}
      >
        {BACKGROUND_KINDS.map((kind) => (
          <option key={kind} value={kind}>
            {e.backgroundKinds[kind]}
          </option>
        ))}
      </select>
      {patternBackground && (
        <div style={{ ...two, marginTop: 8 }}>
          <div>
            <label style={label}>{e.pattern}</label>
            <select
              aria-label={e.pattern}
              value={patternBackground.pattern}
              onChange={(event) =>
                changeTheme({
                  background: {
                    ...patternBackground,
                    pattern: event.target.value as BackgroundPattern,
                  },
                })
              }
              style={{ ...input, width: '100%' }}
            >
              {BACKGROUND_PATTERNS.map((pattern) => (
                <option key={pattern} value={pattern}>
                  {e.patterns[pattern]}
                </option>
              ))}
            </select>
          </div>
          <div>
            <label style={label}>{e.patternInk}</label>
            <input
              aria-label={e.patternInk}
              type="color"
              value={patternBackground.ink}
              onChange={(event) =>
                changeTheme({
                  background: {
                    ...patternBackground,
                    ink: event.target.value,
                  },
                })
              }
              style={{
                width: 48,
                height: 34,
                border: '1px solid var(--border)',
                borderRadius: 6,
                background: 'none',
              }}
            />
          </div>
          <div>
            <label style={label}>{e.patternScale}</label>
            <select
              aria-label={e.patternScale}
              value={patternBackground.scale}
              onChange={(event) =>
                changeTheme({
                  background: {
                    ...patternBackground,
                    scale: event.target.value as PatternScale,
                  },
                })
              }
              style={{ ...input, width: '100%' }}
            >
              {PATTERN_SCALES.map((scale) => (
                <option key={scale} value={scale}>
                  {e.patternScales[scale]}
                </option>
              ))}
            </select>
          </div>
        </div>
      )}
      {document.theme.background.kind !== 'solid' &&
        document.theme.background.kind !== 'pattern' && (
          <div style={{ display: 'flex', gap: 8, alignItems: 'center', marginTop: 8 }}>
            {document.theme.background.kind === 'linear' && (
              <>
                <span style={{ fontSize: 12 }}>{e.angle}</span>
                <input
                  type="number"
                  min={0}
                  max={359}
                  value={document.theme.background.angle}
                  onChange={(event) =>
                    changeTheme({
                      background: {
                        kind: 'linear',
                        angle: Number(event.target.value),
                        stops:
                          document.theme.background.kind === 'linear'
                            ? document.theme.background.stops
                            : [],
                      },
                    })
                  }
                  style={{ ...input, width: 80 }}
                />
              </>
            )}
            {document.theme.background.stops.map((stop, index) => (
              <div key={index} style={{ display: 'flex', alignItems: 'center', gap: 4 }}>
                <input
                  aria-label={`${e.stops} ${index + 1}`}
                  type="color"
                  value={stop.color}
                  onChange={(event) => {
                    const background = document.theme.background;
                    if (background.kind !== 'linear' && background.kind !== 'radial') return;
                    changeTheme({
                      background: {
                        ...background,
                        stops: background.stops.map((item, at) =>
                          at === index ? { ...item, color: event.target.value } : item,
                        ),
                      },
                    });
                  }}
                  style={{ width: 30, height: 26, border: 0, background: 'none' }}
                />
                <input
                  type="number"
                  min={0}
                  max={100}
                  value={stop.at}
                  onChange={(event) => {
                    const background = document.theme.background;
                    if (background.kind !== 'linear' && background.kind !== 'radial') return;
                    changeTheme({
                      background: {
                        ...background,
                        stops: background.stops.map((item, at) =>
                          at === index ? { ...item, at: Number(event.target.value) } : item,
                        ),
                      },
                    });
                  }}
                  style={{ ...input, width: 64 }}
                />
              </div>
            ))}
          </div>
        )}
    </>
  );
}

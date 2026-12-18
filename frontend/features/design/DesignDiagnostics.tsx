'use client';

import type { BuildDiagnostic } from '@/shared/api/types';
import { useTranslation } from '@/shared/i18n';
import { panel } from './styles';

export function DesignDiagnostics({ diagnostics }: { diagnostics: BuildDiagnostic[] }) {
  const { t } = useTranslation();
  const d = t.design;
  if (diagnostics.length === 0) return null;
  return (
    <section style={panel}>
      <h3 style={{ fontSize: 15, fontWeight: 700, marginBottom: 10 }}>{d.diagnostics}</h3>
      <ul style={{ display: 'flex', flexDirection: 'column', gap: 10, paddingLeft: 18 }}>
        {diagnostics.map((item, index) => (
          <li key={index} style={{ fontSize: 14, lineHeight: 1.5 }}>
            <code style={{ fontSize: 12 }}>{item.path}</code> — {item.message}
            {item.recommendation && (
              <span style={{ display: 'block', color: 'var(--text-muted)' }}>
                {item.recommendation}
              </span>
            )}
          </li>
        ))}
      </ul>
    </section>
  );
}

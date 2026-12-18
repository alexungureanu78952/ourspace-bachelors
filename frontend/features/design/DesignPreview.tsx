'use client';

import { useTranslation } from '@/shared/i18n';
import { panel } from './styles';

export function DesignPreview({ previewUrl }: { previewUrl: string | null }) {
  const { t } = useTranslation();
  const d = t.design;
  return (
    <section style={{ ...panel, padding: 0, overflow: 'hidden' }}>
      {previewUrl ? (
        <iframe
          key={previewUrl}
          src={previewUrl}
          sandbox="allow-scripts allow-popups allow-popups-to-escape-sandbox"
          title={d.preview}
          style={{ width: '100%', height: 480, border: 'none', display: 'block' }}
        />
      ) : (
        <p style={{ padding: 24, color: 'var(--text-muted)', fontSize: 14 }}>{d.previewEmpty}</p>
      )}
    </section>
  );
}

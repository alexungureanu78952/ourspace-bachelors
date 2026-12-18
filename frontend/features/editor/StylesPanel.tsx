'use client';

import { StyleGallery } from '@/shared/generation/StyleGallery';
import { useTranslation } from '@/shared/i18n';
import { heading } from './styles';

export function StylesPanel({
  galleryId,
  onSelect,
  galleryNotice,
}: {
  galleryId: string;
  onSelect: (id: string) => void;
  galleryNotice: string;
}) {
  const { t } = useTranslation();
  return (
    <>
      <h3 style={heading}>{t.generation.templates}</h3>
      <StyleGallery selectedId={galleryId} onSelect={onSelect} />
      {galleryNotice && (
        <p role="status" style={{ fontSize: 13, color: 'var(--text-muted)', marginTop: 10 }}>
          {galleryNotice}
        </p>
      )}
    </>
  );
}

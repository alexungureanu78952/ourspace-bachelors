'use client';

import type { Translations } from '@/shared/i18n';
import { assetUrl } from '@/shared/api/assets';
import type { ProfileContent } from '@/shared/api/types';
import { ghostBtn, input, label } from '@/shared/components/styles';
import { fieldset, legend } from './formStyles';

export function AvatarSection({
  e,
  content,
  avatarBusy,
  avatarError,
  onUpload,
  onRemove,
  onAltChange,
}: {
  e: Translations['edit'];
  content: ProfileContent;
  avatarBusy: boolean;
  avatarError: string;
  onUpload: (file: File) => void;
  onRemove: () => void;
  onAltChange: (alt: string) => void;
}) {
  return (
    <fieldset style={fieldset}>
      <legend style={legend}>{e.avatar}</legend>
      <p style={{ color: 'var(--text-muted)', fontSize: 13, lineHeight: 1.5 }}>{e.avatarHint}</p>
      {content.avatar && (
        <img
          src={assetUrl(content.avatar.assetId)}
          alt={content.avatar.alt}
          style={{
            width: 96,
            height: 96,
            objectFit: 'cover',
            borderRadius: 16,
            border: '1px solid var(--border)',
            marginBottom: 10,
          }}
        />
      )}
      <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', alignItems: 'center' }}>
        <label style={{ ...ghostBtn, display: 'inline-flex', cursor: 'pointer' }}>
          {avatarBusy ? e.avatarProcessing : e.uploadAvatar}
          <input
            type="file"
            accept="image/jpeg,image/png,image/webp"
            disabled={avatarBusy}
            style={{ display: 'none' }}
            onChange={(event) => {
              const file = event.target.files?.[0];
              event.target.value = '';
              if (file) onUpload(file);
            }}
          />
        </label>
        {content.avatar && (
          <button type="button" style={ghostBtn} disabled={avatarBusy} onClick={onRemove}>
            {e.removeAvatar}
          </button>
        )}
      </div>
      {content.avatar && (
        <div style={{ marginTop: 10 }}>
          <label htmlFor="avatar-alt" style={label}>
            {e.avatarAlt}
          </label>
          <input
            id="avatar-alt"
            value={content.avatar.alt}
            maxLength={200}
            onChange={(event) => onAltChange(event.target.value)}
            style={input}
          />
        </div>
      )}
      {avatarError && (
        <p style={{ color: 'var(--error-text)', fontSize: 13, marginTop: 8 }}>{avatarError}</p>
      )}
      <p style={{ color: 'var(--text-muted)', fontSize: 12, marginTop: 8 }}>{e.avatarSaveHint}</p>
    </fieldset>
  );
}

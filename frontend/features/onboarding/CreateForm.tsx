'use client';

import { useState } from 'react';
import { createProfile } from './api';
import { ErrorBanner } from '@/shared/components/ErrorBanner';
import { accentBtn, input, label } from '@/shared/components/styles';
import { useTranslation } from '@/shared/i18n';

export function CreateForm({ onCreated }: { onCreated: () => void }) {
  const { t } = useTranslation();
  const c = t.create;
  const [displayName, setDisplayName] = useState('');
  const [handle, setHandle] = useState('');
  const [bio, setBio] = useState('');
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(false);

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault();
    if (!displayName.trim()) {
      setError(c.displayNameRequired);
      return;
    }
    setLoading(true);
    setError('');
    try {
      await createProfile(displayName.trim(), bio, handle.trim() || undefined);
      onCreated();
    } catch (err) {
      setError(err instanceof Error ? err.message : c.fallbackError);
    } finally {
      setLoading(false);
    }
  }

  return (
    <div>
      <h2 style={{ fontSize: 26, fontWeight: 800, marginBottom: 8 }}>{c.title}</h2>
      <p style={{ color: 'var(--text-muted)', fontSize: 14, marginBottom: 36, lineHeight: 1.5 }}>
        {c.subtitle}
      </p>

      {error && <ErrorBanner message={error} />}

      <form
        onSubmit={(e) => void handleSubmit(e)}
        style={{ display: 'flex', flexDirection: 'column', gap: 24 }}
      >
        <div>
          <label htmlFor="create-display-name" style={label}>
            {c.displayName}
          </label>
          <input
            id="create-display-name"
            type="text"
            value={displayName}
            onChange={(e) => setDisplayName(e.target.value)}
            maxLength={200}
            placeholder={c.displayNamePlaceholder}
            style={input}
            required
          />
        </div>

        <div>
          <label htmlFor="create-handle" style={label}>
            {c.handle}{' '}
            <span style={{ fontWeight: 400, color: 'var(--text-muted)' }}>{c.bioOptional}</span>
          </label>
          <input
            id="create-handle"
            type="text"
            value={handle}
            onChange={(e) => setHandle(e.target.value.toLowerCase())}
            maxLength={30}
            pattern="[a-z0-9](?:[a-z0-9-]{1,28}[a-z0-9])?"
            placeholder={c.handlePlaceholder}
            style={input}
          />
          <p style={{ color: 'var(--text-muted)', fontSize: 12, marginTop: 6 }}>{c.handleHint}</p>
        </div>

        <div>
          <label htmlFor="create-bio" style={label}>
            {c.bio}{' '}
            <span style={{ fontWeight: 400, color: 'var(--text-muted)' }}>{c.bioOptional}</span>
          </label>
          <textarea
            id="create-bio"
            value={bio}
            onChange={(e) => setBio(e.target.value)}
            maxLength={2000}
            rows={5}
            placeholder={c.bioPlaceholder}
            style={{ ...input, resize: 'vertical', minHeight: 110 }}
          />
          <div
            style={{ textAlign: 'right', fontSize: 12, color: 'var(--text-muted)', marginTop: 6 }}
          >
            {bio.length} / 2000
          </div>
        </div>

        <button
          type="submit"
          disabled={loading}
          style={{
            ...accentBtn,
            opacity: loading ? 0.65 : 1,
            cursor: loading ? 'not-allowed' : 'pointer',
            alignSelf: 'flex-start',
          }}
        >
          {loading ? c.submitting : c.submit}
        </button>
      </form>
    </div>
  );
}

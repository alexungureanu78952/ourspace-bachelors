'use client';

import type { Translations } from '@/shared/i18n';
import type { ProfileContent } from '@/shared/api/types';
import { input, label } from '@/shared/components/styles';
import { fieldset, optionalStyle, twoColumns } from './formStyles';

export function BasicsSection({
  e,
  content,
  update,
}: {
  e: Translations['edit'];
  content: ProfileContent;
  update: <K extends keyof ProfileContent>(key: K, value: ProfileContent[K]) => void;
}) {
  return (
    <fieldset style={fieldset}>
      <div>
        <label htmlFor="content-display-name" style={label}>
          {e.displayName}
        </label>
        <input
          id="content-display-name"
          value={content.displayName}
          onChange={(event) => update('displayName', event.target.value)}
          maxLength={200}
          required
          style={input}
        />
      </div>
      <div style={twoColumns}>
        <div>
          <label htmlFor="content-tagline" style={label}>
            {e.tagline} <span style={optionalStyle}>{e.optional}</span>
          </label>
          <input
            id="content-tagline"
            value={content.tagline}
            onChange={(event) => update('tagline', event.target.value)}
            maxLength={120}
            style={input}
          />
        </div>
        <div>
          <label htmlFor="content-mood" style={label}>
            {e.mood} <span style={optionalStyle}>{e.optional}</span>
          </label>
          <input
            id="content-mood"
            value={content.mood}
            onChange={(event) => update('mood', event.target.value)}
            maxLength={80}
            style={input}
          />
        </div>
      </div>
      <div>
        <label htmlFor="content-bio" style={label}>
          {e.bio} <span style={optionalStyle}>{e.optional}</span>
        </label>
        <textarea
          id="content-bio"
          value={content.bio}
          onChange={(event) => update('bio', event.target.value)}
          maxLength={2000}
          rows={5}
          style={{ ...input, resize: 'vertical', minHeight: 120 }}
        />
      </div>
    </fieldset>
  );
}

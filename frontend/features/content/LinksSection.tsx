'use client';

import type { Translations } from '@/shared/i18n';
import type { ProfileContent } from '@/shared/api/types';
import { ghostBtn, input, label } from '@/shared/components/styles';
import { card, fieldset, legend, removeButton, twoColumns } from './formStyles';
import { newId } from './model';

export function LinksSection({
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
      <legend style={legend}>{e.links}</legend>
      <p style={{ color: 'var(--text-muted)', fontSize: 13, lineHeight: 1.5 }}>{e.linksHint}</p>
      {content.links.map((link, index) => (
        <div key={link.id} style={card}>
          <div style={twoColumns}>
            <div>
              <label htmlFor={'link-label-' + link.id} style={label}>
                {e.linkLabel}
              </label>
              <input
                id={'link-label-' + link.id}
                value={link.label}
                maxLength={80}
                onChange={(event) =>
                  update(
                    'links',
                    content.links.map((item, at) =>
                      at === index ? { ...item, label: event.target.value } : item,
                    ),
                  )
                }
                style={input}
              />
            </div>
            <div>
              <label htmlFor={'link-url-' + link.id} style={label}>
                {e.linkUrl}
              </label>
              <input
                id={'link-url-' + link.id}
                type="url"
                inputMode="url"
                value={link.url}
                maxLength={2048}
                placeholder="https://example.com"
                onChange={(event) =>
                  update(
                    'links',
                    content.links.map((item, at) =>
                      at === index ? { ...item, url: event.target.value } : item,
                    ),
                  )
                }
                style={input}
              />
            </div>
          </div>
          <button
            type="button"
            style={removeButton}
            onClick={() =>
              update(
                'links',
                content.links.filter((_, at) => at !== index),
              )
            }
          >
            {e.remove}
          </button>
        </div>
      ))}
      <button
        type="button"
        style={ghostBtn}
        disabled={content.links.length >= 20}
        onClick={() =>
          update('links', [...content.links, { id: newId('link'), label: '', url: '' }])
        }
      >
        {e.addLink}
      </button>
    </fieldset>
  );
}

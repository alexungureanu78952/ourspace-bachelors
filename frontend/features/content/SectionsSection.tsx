'use client';

import type { Translations } from '@/shared/i18n';
import type { ProfileContent } from '@/shared/api/types';
import { ghostBtn, input, label } from '@/shared/components/styles';
import { card, fieldset, legend, removeButton } from './formStyles';
import { newId } from './model';

export function SectionsSection({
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
      <legend style={legend}>{e.sections}</legend>
      {content.sections.map((section, index) => (
        <div key={section.id} style={card}>
          <label htmlFor={'section-heading-' + section.id} style={label}>
            {e.sectionHeading}
          </label>
          <input
            id={'section-heading-' + section.id}
            value={section.heading}
            maxLength={120}
            onChange={(event) =>
              update(
                'sections',
                content.sections.map((item, at) =>
                  at === index ? { ...item, heading: event.target.value } : item,
                ),
              )
            }
            style={input}
          />
          <label htmlFor={'section-body-' + section.id} style={{ ...label, marginTop: 10 }}>
            {e.sectionBody}
          </label>
          <textarea
            id={'section-body-' + section.id}
            value={section.body}
            maxLength={4000}
            rows={4}
            onChange={(event) =>
              update(
                'sections',
                content.sections.map((item, at) =>
                  at === index ? { ...item, body: event.target.value } : item,
                ),
              )
            }
            style={{ ...input, resize: 'vertical' }}
          />
          <button
            type="button"
            onClick={() =>
              update(
                'sections',
                content.sections.filter((_, at) => at !== index),
              )
            }
            style={removeButton}
          >
            {e.remove}
          </button>
        </div>
      ))}
      <button
        type="button"
        style={ghostBtn}
        disabled={content.sections.length >= 20}
        onClick={() =>
          update('sections', [...content.sections, { id: newId('section'), heading: '', body: '' }])
        }
      >
        {e.addSection}
      </button>
    </fieldset>
  );
}

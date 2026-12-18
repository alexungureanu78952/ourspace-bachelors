'use client';

import type { Translations } from '@/shared/i18n';
import type { ProfileContent } from '@/shared/api/types';
import { ghostBtn, input, label } from '@/shared/components/styles';
import { card, fieldset, legend, removeButton, twoColumns } from './formStyles';

export function FactsSection({
  e,
  content,
  update,
}: {
  e: Translations['edit'];
  content: ProfileContent;
  update: <K extends keyof ProfileContent>(key: K, value: ProfileContent[K]) => void;
}) {
  const factsId = content.facts[0]?.id ?? 'facts';
  const factItems = content.facts.flatMap((group) => group.items);
  const setFactItems = (items: ProfileContent['facts'][number]['items']): void =>
    update('facts', items.length > 0 ? [{ id: factsId, title: '', items }] : []);
  return (
    <fieldset style={fieldset}>
      <legend style={legend}>{e.facts}</legend>
      <p style={{ color: 'var(--text-muted)', fontSize: 13, lineHeight: 1.5 }}>{e.factsHint}</p>
      {factItems.map((item, index) => (
        <div key={index} style={card}>
          <div style={twoColumns}>
            <div>
              <label htmlFor={'fact-label-' + String(index)} style={label}>
                {e.factLabel}
              </label>
              <input
                id={'fact-label-' + String(index)}
                value={item.label}
                maxLength={60}
                onChange={(event) =>
                  setFactItems(
                    factItems.map((fact, at) =>
                      at === index ? { ...fact, label: event.target.value } : fact,
                    ),
                  )
                }
                style={input}
              />
            </div>
            <div>
              <label htmlFor={'fact-value-' + String(index)} style={label}>
                {e.factValue}
              </label>
              <input
                id={'fact-value-' + String(index)}
                value={item.value}
                maxLength={200}
                onChange={(event) =>
                  setFactItems(
                    factItems.map((fact, at) =>
                      at === index ? { ...fact, value: event.target.value } : fact,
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
            onClick={() => setFactItems(factItems.filter((_, at) => at !== index))}
          >
            {e.remove}
          </button>
        </div>
      ))}
      <button
        type="button"
        style={ghostBtn}
        disabled={factItems.length >= 20}
        onClick={() => setFactItems([...factItems, { label: '', value: '' }])}
      >
        {e.addFactItem}
      </button>
    </fieldset>
  );
}

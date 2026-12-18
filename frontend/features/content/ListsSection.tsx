'use client';

import type { Translations } from '@/shared/i18n';
import type { ProfileContent } from '@/shared/api/types';
import { ghostBtn, input, label } from '@/shared/components/styles';
import { card, fieldset, legend, removeButton } from './formStyles';
import { newId } from './model';

export function ListsSection({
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
      <legend style={legend}>{e.lists}</legend>
      {content.lists.map((list, index) => (
        <div key={list.id} style={card}>
          <label htmlFor={'list-title-' + list.id} style={label}>
            {e.listTitle}
          </label>
          <input
            id={'list-title-' + list.id}
            value={list.title}
            maxLength={80}
            onChange={(event) =>
              update(
                'lists',
                content.lists.map((item, at) =>
                  at === index ? { ...item, title: event.target.value } : item,
                ),
              )
            }
            style={input}
          />
          <label htmlFor={'list-items-' + list.id} style={{ ...label, marginTop: 10 }}>
            {e.listItems}
          </label>
          <textarea
            id={'list-items-' + list.id}
            value={list.items.join('\n')}
            rows={4}
            placeholder={e.listItemsHint}
            onChange={(event) =>
              update(
                'lists',
                content.lists.map((item, at) =>
                  at === index ? { ...item, items: event.target.value.split('\n') } : item,
                ),
              )
            }
            style={{ ...input, resize: 'vertical' }}
          />
          <button
            type="button"
            onClick={() =>
              update(
                'lists',
                content.lists.filter((_, at) => at !== index),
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
        disabled={content.lists.length >= 10}
        onClick={() =>
          update('lists', [...content.lists, { id: newId('list'), title: '', items: [] }])
        }
      >
        {e.addList}
      </button>
    </fieldset>
  );
}

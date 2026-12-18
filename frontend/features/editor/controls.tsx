'use client';

import type { ProfileContent } from '@/shared/api/types';
import { input, label } from '@/shared/components/styles';

export function Choice({
  label: text,
  value,
  options,
  optionLabel,
  onChange,
}: {
  label: string;
  value: string;
  options: readonly string[];
  optionLabel?: (option: string) => string;
  onChange: (value: string) => void;
}) {
  return (
    <div style={{ minWidth: 0 }}>
      <label style={label}>{text}</label>
      <select
        aria-label={text}
        value={value}
        onChange={(event) => onChange(event.target.value)}
        style={{ ...input, width: '100%' }}
      >
        {options.map((option) => (
          <option key={option} value={option}>
            {optionLabel ? optionLabel(option) : option}
          </option>
        ))}
      </select>
    </div>
  );
}

export function Field({
  label: text,
  value,
  onChange,
}: {
  label: string;
  value: string;
  onChange: (value: string) => void;
}) {
  return (
    <div style={{ marginTop: 8 }}>
      <label style={label}>{text}</label>
      <input
        aria-label={text}
        value={value}
        maxLength={80}
        onChange={(event) => onChange(event.target.value)}
        style={input}
      />
    </div>
  );
}

export function ContentChoice({
  label: text,
  type,
  value,
  content,
  onChange,
}: {
  label: string;
  type: 'section' | 'list' | 'facts';
  value: string;
  content: ProfileContent;
  onChange: (value: string) => void;
}) {
  const items =
    type === 'section' ? content.sections : type === 'list' ? content.lists : content.facts;
  return (
    <div style={{ marginTop: 8 }}>
      <label style={label}>{text}</label>
      <select
        aria-label={text}
        value={value}
        onChange={(event) => onChange(event.target.value)}
        style={{ ...input, width: '100%' }}
      >
        {items.map((item) => (
          <option key={item.id} value={item.id}>
            {type === 'facts'
              ? ((item as ProfileContent['facts'][number]).items[0]?.label ?? item.id)
              : item.id}
          </option>
        ))}
      </select>
    </div>
  );
}

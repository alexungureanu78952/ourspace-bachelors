'use client';

import { label } from '@/shared/components/styles';
import { codeEditor } from './styles';

export function SourceEditor({
  id,
  title,
  value,
  onChange,
}: {
  id: string;
  title: string;
  value: string;
  onChange: (value: string) => void;
}) {
  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 6, marginTop: 12 }}>
      <label htmlFor={id} style={label}>
        {title}
      </label>
      <textarea
        id={id}
        value={value}
        rows={14}
        spellCheck={false}
        onChange={(event) => onChange(event.target.value)}
        style={codeEditor}
      />
    </div>
  );
}

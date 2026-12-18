'use client';

import { useId } from 'react';
import { useTranslation } from '@/shared/i18n';
import { input, label } from '@/shared/components/styles';
import type { GenerationMode } from './types';

const MODES: readonly GenerationMode[] = ['plan', 'document', 'theme', 'ranked', 'repair'];

export function GenerationModePicker({
  mode,
  canRepair,
  onChange,
}: {
  mode: GenerationMode;
  canRepair: boolean;
  onChange: (mode: GenerationMode) => void;
}) {
  const { t } = useTranslation();
  const selectId = useId();
  const unavailable = mode === 'repair' && !canRepair;
  return (
    <div>
      <label htmlFor={selectId} style={{ ...label, marginBottom: 4 }}>
        {t.generation.modeLabel}
      </label>
      <select
        id={selectId}
        aria-label={t.generation.modeLabel}
        value={mode}
        onChange={(event) => onChange(event.target.value as GenerationMode)}
        style={{ ...input, width: '100%' }}
      >
        {MODES.map((choice) => (
          <option key={choice} value={choice} disabled={choice === 'repair' && !canRepair}>
            {t.generation.modes[choice]}
          </option>
        ))}
      </select>
      <p aria-live="polite" style={{ fontSize: 12, color: 'var(--text-muted)', marginTop: 7 }}>
        {unavailable ? t.generation.repairUnavailable : t.generation.hints[mode]}
      </p>
    </div>
  );
}

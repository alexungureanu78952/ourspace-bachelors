'use client';

import { TEMPLATES } from '../../../runtime/document/src/templates.js';
import type { ProfileContent } from '@/shared/api/types';
import type { GenerationMode, GenerationRun } from '@/shared/generation/types';
import { GenerationModePicker } from '@/shared/generation/GenerationModePicker';
import { IdeaComparison } from '@/shared/generation/IdeaComparison';
import { accentBtn, ghostBtn, input, label } from '@/shared/components/styles';
import { useTranslation } from '@/shared/i18n';
import { heading, hint } from './styles';

export function AiPanel({
  mode,
  revisionId,
  onModeChange,
  templateId,
  onTemplateIdChange,
  description,
  onDescriptionChange,
  busy,
  runActive,
  run,
  onGenerate,
  onStop,
  alternatives,
  content,
  onChoose,
  ideaNotice,
}: {
  mode: GenerationMode;
  revisionId: string | null;
  onModeChange: (mode: GenerationMode) => void;
  templateId: string | null;
  onTemplateIdChange: (id: string) => void;
  description: string;
  onDescriptionChange: (value: string) => void;
  busy: boolean;
  runActive: boolean;
  run: GenerationRun | null;
  onGenerate: () => void;
  onStop: () => void;
  alternatives: string[];
  content: ProfileContent;
  onChoose: (json: string) => void;
  ideaNotice: string;
}) {
  const { t } = useTranslation();
  return (
    <>
      <h3 style={heading}>{t.design.ai.title}</h3>
      <p style={hint}>{t.design.ai.hint}</p>
      <GenerationModePicker mode={mode} canRepair={Boolean(revisionId)} onChange={onModeChange} />
      {mode === 'theme' && (
        <div style={{ marginTop: 10 }}>
          <label htmlFor="editor-theme-style" style={{ ...label, marginBottom: 4 }}>
            {t.generation.baseStyle}
          </label>
          <select
            id="editor-theme-style"
            value={templateId ?? TEMPLATES[0].id}
            onChange={(event) => onTemplateIdChange(event.target.value)}
            style={{ ...input, width: '100%' }}
          >
            {TEMPLATES.map((template) => (
              <option key={template.id} value={template.id}>
                {template.name} · {template.era}
              </option>
            ))}
          </select>
        </div>
      )}
      <textarea
        aria-label={t.design.ai.title}
        value={description}
        onChange={(event) => onDescriptionChange(event.target.value)}
        rows={3}
        maxLength={2000}
        placeholder={t.design.ai.placeholder}
        style={{ ...input, resize: 'vertical', marginTop: 12 }}
      />
      <div style={{ display: 'flex', gap: 10, marginTop: 8, flexWrap: 'wrap' }}>
        <button
          onClick={onGenerate}
          disabled={busy || description.trim().length === 0}
          style={accentBtn}
        >
          {t.design.ai.generate}
        </button>
        {runActive && (
          <button onClick={onStop} style={ghostBtn}>
            {t.design.ai.cancel}
          </button>
        )}
        {run && (
          <span style={{ fontSize: 13, color: 'var(--text-muted)', alignSelf: 'center' }}>
            {t.design.ai[run.status]}
          </span>
        )}
      </div>
      {alternatives.length > 1 && (
        <div
          style={{
            marginTop: 18,
            paddingTop: 16,
            borderTop: '1px solid var(--border)',
          }}
        >
          <IdeaComparison
            alternatives={alternatives}
            content={content}
            busy={busy}
            onChoose={onChoose}
          />
          {ideaNotice && (
            <p role="status" style={{ fontSize: 13, color: 'var(--text-muted)', marginTop: 8 }}>
              {ideaNotice}
            </p>
          )}
        </div>
      )}
    </>
  );
}

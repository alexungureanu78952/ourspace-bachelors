'use client';

import { TEMPLATES } from '../../../runtime/document/src/templates.js';
import type { ProfileContent } from '@/shared/api/types';
import type { GenerationMode, GenerationRun } from '@/shared/generation/types';
import { GenerationModePicker } from '@/shared/generation/GenerationModePicker';
import { IdeaComparison } from '@/shared/generation/IdeaComparison';
import { accentBtn, ghostBtn, input, label } from '@/shared/components/styles';
import { useTranslation } from '@/shared/i18n';
import { heading, panel } from './styles';

export function GenerationSection({
  latestRevisionId,
  generationMode,
  onModeChange,
  generationTemplate,
  onTemplateChange,
  description,
  onDescriptionChange,
  busy,
  runActive,
  run,
  onGenerate,
  onStop,
  alternatives,
  content,
  applyingIdea,
  onChoose,
  onOpenEditor,
}: {
  latestRevisionId: string | null;
  generationMode: GenerationMode;
  onModeChange: (mode: GenerationMode) => void;
  generationTemplate: string;
  onTemplateChange: (id: string) => void;
  description: string;
  onDescriptionChange: (value: string) => void;
  busy: boolean;
  runActive: boolean;
  run: GenerationRun | null;
  onGenerate: () => void;
  onStop: () => void;
  alternatives: string[];
  content: ProfileContent;
  applyingIdea: boolean;
  onChoose: (json: string, index: number) => void;
  onOpenEditor: () => void;
}) {
  const { t } = useTranslation();
  const p = t.profile;
  return (
    <section style={panel}>
      <h2 style={heading}>{p.aiTitle}</h2>
      <p style={{ color: 'var(--text-muted)', fontSize: 13, lineHeight: 1.5 }}>{p.aiHint}</p>
      <div style={{ marginTop: 10 }}>
        <GenerationModePicker
          mode={generationMode}
          canRepair={Boolean(latestRevisionId)}
          onChange={onModeChange}
        />
      </div>
      {generationMode === 'theme' && (
        <div style={{ marginTop: 8 }}>
          <label htmlFor="generation-template" style={label}>
            {t.generation.templates}
          </label>
          <select
            id="generation-template"
            value={generationTemplate}
            onChange={(event) => onTemplateChange(event.target.value)}
            style={input}
          >
            {(['core', 'retro', 'modern', 'seasonal'] as const).map((category) => (
              <optgroup key={category} label={t.generation.filters[category]}>
                {TEMPLATES.filter((template) => template.category === category).map((template) => (
                  <option key={template.id} value={template.id}>
                    {template.name} · {template.era}
                  </option>
                ))}
              </optgroup>
            ))}
          </select>
        </div>
      )}
      <textarea
        aria-label={p.aiTitle}
        value={description}
        onChange={(event) => onDescriptionChange(event.target.value)}
        rows={4}
        maxLength={2000}
        placeholder={p.aiPlaceholder}
        style={{ ...input, resize: 'vertical', marginTop: 10 }}
      />
      <div style={{ display: 'flex', gap: 8, marginTop: 10, flexWrap: 'wrap' }}>
        <button
          onClick={onGenerate}
          disabled={busy || runActive || description.trim().length === 0}
          style={accentBtn}
        >
          {t.design.ai.generate}
        </button>
        {runActive && (
          <button onClick={onStop} style={ghostBtn}>
            {t.design.ai.cancel}
          </button>
        )}
      </div>
      {run && (
        <p aria-live="polite" style={{ color: 'var(--text-muted)', fontSize: 13, marginTop: 10 }}>
          {runActive &&
            run.modelCalls > 0 &&
            `${t.design.ai.attempt} ${run.modelCalls}/${run.maxModelCalls} · `}
          {t.design.ai[run.status]}
          {run.status === 'exhausted' && run.diagnostics[0] ? ` ${run.diagnostics[0].message}` : ''}
        </p>
      )}
      {run && !runActive && run.currentRevisionId && (
        <button onClick={onOpenEditor} style={{ ...ghostBtn, marginTop: 10 }}>
          {p.openEditor}
        </button>
      )}
      {alternatives.length > 1 && (
        <div style={{ marginTop: 14 }}>
          <IdeaComparison
            alternatives={alternatives}
            content={content}
            busy={applyingIdea}
            onChoose={onChoose}
          />
        </div>
      )}
    </section>
  );
}

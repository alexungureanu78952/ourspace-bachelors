'use client';

import type { SourceFiles } from '@/shared/api/types';
import { accentBtn, ghostBtn, label } from '@/shared/components/styles';
import { useTranslation } from '@/shared/i18n';
import { SourceEditor } from './SourceEditor';
import type { Authoring, DocumentParseResult } from './model';
import { codeEditor, panel } from './styles';

export function DesignSourceSection({
  authoring,
  documentText,
  onDocumentTextChange,
  validation,
  files,
  onFileChange,
  onReload,
  busy,
  onSaveAndBuild,
  status,
}: {
  authoring: Authoring;
  documentText: string;
  onDocumentTextChange: (value: string) => void;
  validation: DocumentParseResult | null;
  files: SourceFiles;
  onFileChange: (name: keyof SourceFiles, value: string) => void;
  onReload: () => void;
  busy: boolean;
  onSaveAndBuild: () => void;
  status: string | null;
}) {
  const { t } = useTranslation();
  const d = t.design;
  return (
    <section style={panel}>
      <div
        style={{
          display: 'flex',
          justifyContent: 'space-between',
          alignItems: 'center',
          gap: 8,
          marginBottom: 10,
          flexWrap: 'wrap',
        }}
      >
        <div>
          <h3 style={{ fontSize: 15, fontWeight: 700 }}>
            {authoring === 'document' ? d.documentSource : d.source}
          </h3>
          <p style={{ color: 'var(--text-muted)', fontSize: 12, marginTop: 4 }}>
            {authoring === 'document' ? d.documentHint : d.subtitle}
          </p>
        </div>
        <button onClick={onReload} style={ghostBtn}>
          {d.reset}
        </button>
      </div>

      {authoring === 'document' ? (
        <>
          <label htmlFor="profile-json" style={label}>
            profile.json
          </label>
          <textarea
            id="profile-json"
            value={documentText}
            onChange={(event) => onDocumentTextChange(event.target.value)}
            rows={24}
            spellCheck={false}
            style={codeEditor}
          />
          <p
            role="status"
            style={{
              color: validation?.success ? 'var(--text-muted)' : 'var(--error-text)',
              fontSize: 12,
              marginTop: 8,
              whiteSpace: 'pre-wrap',
            }}
          >
            {validation?.success ? d.validDocument : validation?.error}
          </p>
        </>
      ) : (
        <>
          <SourceEditor
            id="profile-tsx"
            title={d.source}
            value={files['Profile.tsx']}
            onChange={(value) => onFileChange('Profile.tsx', value)}
          />
          <SourceEditor
            id="styles-css"
            title={d.styles}
            value={files['styles.css']}
            onChange={(value) => onFileChange('styles.css', value)}
          />
        </>
      )}

      <div
        style={{
          display: 'flex',
          gap: 8,
          alignItems: 'center',
          flexWrap: 'wrap',
          marginTop: 12,
        }}
      >
        <button
          onClick={onSaveAndBuild}
          disabled={busy || (authoring === 'document' && !validation?.success)}
          style={accentBtn}
        >
          {busy ? d.saving : d.saveAndBuild}
        </button>
        {status && (
          <p role="status" style={{ color: 'var(--text-muted)', fontSize: 13 }}>
            {status}
          </p>
        )}
      </div>
    </section>
  );
}

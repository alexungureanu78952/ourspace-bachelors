'use client';

import { accentBtn, ghostBtn } from '@/shared/components/styles';
import { useTranslation } from '@/shared/i18n';
import type { ProfilePublicationState } from './useProfilePublication';

export function PublishReview({
  state,
  rebuild,
}: {
  state: ProfilePublicationState;
  rebuild: () => void;
}) {
  const { t } = useTranslation();
  const p = t.profile;
  const { validation } = state;
  if (!state.reviewOpen) return null;
  return (
    <div ref={state.reviewRef} style={{ marginTop: 14, display: 'grid', gap: 10 }}>
      {state.reviewError ? (
        <div>
          <p role="alert" style={{ fontSize: 13, color: 'var(--error-text)' }}>
            {state.reviewError}
          </p>
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', marginTop: 8 }}>
            <button
              onClick={() =>
                state.reviewArtifactId && void state.loadValidation(state.reviewArtifactId)
              }
              style={ghostBtn}
            >
              {p.retry}
            </button>
            <button onClick={() => state.setReviewOpen(false)} style={ghostBtn}>
              {p.close}
            </button>
          </div>
        </div>
      ) : !validation ? (
        <p style={{ fontSize: 13 }}>{t.design.saving}</p>
      ) : (
        <>
          {validation.errors.length > 0 && (
            <div>
              <strong style={{ fontSize: 13, color: 'var(--error-text)' }}>
                {p.validationErrors}
              </strong>
              <ul style={{ paddingLeft: 18, fontSize: 12, marginTop: 6 }}>
                {validation.errors.map((item, index) => (
                  <li key={index}>{item.message}</li>
                ))}
              </ul>
              {validation.errors.some((item) => item.code === 'CONTENT_STALE') && (
                <button onClick={rebuild} style={ghostBtn}>
                  {p.rebuild}
                </button>
              )}
            </div>
          )}
          {validation.warnings.length > 0 && (
            <div>
              <strong style={{ fontSize: 13, color: 'var(--warning-text)' }}>
                {p.validationWarnings}
              </strong>
              <ul style={{ paddingLeft: 18, fontSize: 12, marginTop: 6 }}>
                {validation.warnings.map((item, index) => (
                  <li key={index}>{item.message}</li>
                ))}
              </ul>
              <label style={{ fontSize: 12, display: 'flex', gap: 6 }}>
                <input
                  type="checkbox"
                  checked={state.acceptWarnings}
                  onChange={(event) => state.setAcceptWarnings(event.target.checked)}
                />
                {p.warningsConsent}
              </label>
            </div>
          )}
          <label style={{ fontSize: 12, display: 'flex', gap: 6 }}>
            <input
              type="checkbox"
              checked={state.acceptModeration}
              onChange={(event) => state.setAcceptModeration(event.target.checked)}
            />
            {p.moderationConsent}
          </label>
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
            <button
              onClick={() => void state.publish()}
              disabled={
                state.publishing ||
                !state.acceptModeration ||
                validation.errors.length > 0 ||
                (validation.warnings.length > 0 && !state.acceptWarnings)
              }
              style={accentBtn}
            >
              {state.publishing ? p.publishing : p.publishNow}
            </button>
            <button onClick={() => state.setReviewOpen(false)} style={ghostBtn}>
              {p.close}
            </button>
          </div>
        </>
      )}
    </div>
  );
}

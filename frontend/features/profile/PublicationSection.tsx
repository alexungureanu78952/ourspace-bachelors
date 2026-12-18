'use client';

import { ghostBtn, input } from '@/shared/components/styles';
import { useTranslation } from '@/shared/i18n';
import type { ProfilePublicationState } from './useProfilePublication';
import { heading, panel } from './styles';
import { PublishReview } from './PublishReview';
import { PublicationHistory } from './PublicationHistory';

export function PublicationSection({
  state,
  rebuild,
}: {
  state: ProfilePublicationState;
  rebuild: () => void;
}) {
  const { t } = useTranslation();
  const p = t.profile;
  const { publication } = state;
  const revoked = publication?.moderationReason?.startsWith('Revoked') ?? false;
  return (
    <section style={panel}>
      <h2 style={heading}>{p.publication}</h2>
      <p style={{ color: 'var(--text-muted)', fontSize: 13, marginBottom: 10 }}>
        {publication?.artifactId
          ? publication.moderationStatus === 'approved'
            ? `${p.published} · v${publication.version}`
            : publication.moderationStatus === 'rejected'
              ? p.moderationRejected
              : publication.moderationStatus === 'pending_human'
                ? p.pendingHuman
                : p.pendingAi
          : p.notPublished}
      </p>
      {publication?.moderationStatus === 'rejected' && publication.moderationReason && (
        <p style={{ color: 'var(--text-muted)', fontSize: 12, marginBottom: 10 }}>
          {p.moderationReason}: {publication.moderationReason}
        </p>
      )}
      {publication?.moderationStatus === 'rejected' &&
        publication.moderationReviewId &&
        !revoked && (
          <div style={{ display: 'grid', gap: 8, marginBottom: 12 }}>
            <p style={{ color: 'var(--text-muted)', fontSize: 12, lineHeight: 1.5 }}>
              {p.appealHint}
            </p>
            <textarea
              aria-label={p.appeal}
              value={state.appealNotes}
              onChange={(event) => state.setAppealNotes(event.target.value)}
              rows={3}
              maxLength={2000}
              placeholder={p.appealPlaceholder}
              style={{ ...input, resize: 'vertical' }}
            />
            <button
              onClick={() => void state.submitAppeal()}
              disabled={state.appealing || state.appealNotes.trim().length === 0}
              style={ghostBtn}
            >
              {state.appealing ? p.appealing : p.appeal}
            </button>
          </div>
        )}
      <p
        style={{
          color: 'var(--text-muted)',
          fontSize: 12,
          lineHeight: 1.5,
          marginBottom: 10,
        }}
      >
        {p.moderationNote}
      </p>
      <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
        {state.page && (
          <button onClick={state.reviewCurrent} style={ghostBtn}>
            {p.reviewPublish}
          </button>
        )}
        {publication?.artifactId && !state.confirmingUnpublish && (
          <button
            onClick={() => state.setConfirmingUnpublish(true)}
            disabled={state.unpublishing}
            style={ghostBtn}
          >
            {state.unpublishing ? p.unpublishing : p.unpublish}
          </button>
        )}
      </div>
      {state.confirmingUnpublish && publication?.artifactId && (
        <div
          style={{
            marginTop: 10,
            padding: '10px 12px',
            border: '1px solid var(--border)',
            borderRadius: 8,
            display: 'grid',
            gap: 8,
          }}
        >
          <p style={{ fontSize: 13, color: 'var(--text-muted)' }}>{p.unpublishConfirm}</p>
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
            <button
              onClick={() => void state.unpublish()}
              disabled={state.unpublishing}
              style={ghostBtn}
            >
              {state.unpublishing ? p.unpublishing : p.unpublish}
            </button>
            <button
              onClick={() => state.setConfirmingUnpublish(false)}
              disabled={state.unpublishing}
              style={ghostBtn}
            >
              {p.cancel}
            </button>
          </div>
        </div>
      )}
      {state.pendingRestore && (
        <div
          style={{
            marginTop: 10,
            padding: '10px 12px',
            border: '1px solid var(--border)',
            borderRadius: 8,
            display: 'grid',
            gap: 8,
          }}
        >
          <p style={{ fontSize: 13, color: 'var(--text-muted)' }}>
            {p.restorePrompt} (v{state.pendingRestore.publicationVersion})
          </p>
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
            <button
              onClick={() => void state.confirmRestore()}
              disabled={state.restoring}
              style={ghostBtn}
            >
              {state.restoring ? p.restoring : p.restore}
            </button>
            <button onClick={state.cancelRestore} disabled={state.restoring} style={ghostBtn}>
              {p.cancel}
            </button>
          </div>
        </div>
      )}
      <PublishReview state={state} rebuild={rebuild} />

      <div
        style={{
          marginTop: 18,
          paddingTop: 14,
          borderTop: '1px solid var(--border)',
        }}
      >
        <h3 style={{ ...heading, marginBottom: 4 }}>{p.history}</h3>
        <p style={{ color: 'var(--text-muted)', fontSize: 12, marginBottom: 10 }}>
          {p.restoreHint}
        </p>
        <PublicationHistory
          history={state.history}
          publication={publication}
          onRestore={state.restore}
        />
      </div>
    </section>
  );
}

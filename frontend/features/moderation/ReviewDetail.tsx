'use client';

import type { ModerationReviewDetail } from './api';
import { accentBtn, ghostBtn, label } from '@/shared/components/styles';
import { heading, panel } from './styles';
import { ReviewContentPreview } from './ReviewContentPreview';
import { RevokeArtifactForm } from './RevokeArtifactForm';

export function ReviewDetail({
  detail,
  notes,
  onNotesChange,
  revokeReason,
  onRevokeReasonChange,
  busy,
  revoking,
  onDecide,
  onRevoke,
}: {
  detail: ModerationReviewDetail | null;
  notes: string;
  onNotesChange: (notes: string) => void;
  revokeReason: string;
  onRevokeReasonChange: (reason: string) => void;
  busy: boolean;
  revoking: boolean;
  onDecide: (approve: boolean) => void;
  onRevoke: () => void;
}) {
  return (
    <section style={panel}>
      {!detail && <p style={{ color: 'var(--text-muted)' }}>Select a review.</p>}
      {detail && (
        <>
          <h2 style={heading}>{detail.displayName}</h2>
          <p style={{ color: 'var(--text-muted)', fontSize: 13 }}>@{detail.handle}</p>
          {detail.review.reason && (
            <p style={{ color: 'var(--text-muted)', fontSize: 12, marginTop: 10 }}>
              AI reason: {detail.review.reason}
            </p>
          )}
          {detail.review.categories && (
            <p style={{ color: 'var(--text-muted)', fontSize: 12 }}>
              Categories: {detail.review.categories}
            </p>
          )}
          {detail.review.appealNotes && (
            <p style={{ fontSize: 13, marginTop: 10 }}>
              <strong>Owner appeal:</strong> {detail.review.appealNotes}
            </p>
          )}
          <ReviewContentPreview content={detail.content} />
          <div style={{ marginTop: 14 }}>
            <label htmlFor="moderation-notes" style={label}>
              Notes
            </label>
            <textarea
              id="moderation-notes"
              value={notes}
              onChange={(event) => onNotesChange(event.target.value)}
              rows={3}
              maxLength={2000}
              style={{
                width: '100%',
                padding: 8,
                borderRadius: 8,
                background: 'var(--surface-2)',
                border: '1px solid var(--border)',
                color: 'var(--text)',
              }}
            />
          </div>
          <div style={{ display: 'flex', gap: 8, marginTop: 12, flexWrap: 'wrap' }}>
            <button onClick={() => onDecide(true)} disabled={busy} style={accentBtn}>
              Approve and publish
            </button>
            <button onClick={() => onDecide(false)} disabled={busy} style={ghostBtn}>
              Keep rejected
            </button>
          </div>
          <RevokeArtifactForm
            reason={revokeReason}
            onReasonChange={onRevokeReasonChange}
            revoking={revoking}
            onRevoke={onRevoke}
          />
        </>
      )}
    </section>
  );
}

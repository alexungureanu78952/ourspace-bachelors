'use client';

import type { ModerationReview } from './api';
import { heading, panel } from './styles';

export function ReviewQueue({
  reviews,
  selectedId,
  onOpen,
}: {
  reviews: ModerationReview[];
  selectedId: string | null;
  onOpen: (review: ModerationReview) => void;
}) {
  return (
    <section style={panel}>
      <h2 style={heading}>Waiting for a human decision</h2>
      {reviews.length === 0 && <p style={{ color: 'var(--text-muted)' }}>Nothing waiting.</p>}
      <div style={{ display: 'grid', gap: 8 }}>
        {reviews.map((review) => (
          <button
            key={review.id}
            onClick={() => onOpen(review)}
            style={{
              textAlign: 'left',
              background: selectedId === review.id ? 'var(--surface-2)' : 'none',
              border: '1px solid var(--border)',
              borderRadius: 8,
              padding: '10px 12px',
              color: 'var(--text)',
              cursor: 'pointer',
            }}
          >
            <strong style={{ fontSize: 13 }}>{review.displayName ?? review.profileId}</strong>
            <span style={{ display: 'block', color: 'var(--text-muted)', fontSize: 12 }}>
              {review.handle ? `@${review.handle} · ` : ''}
              {review.reason ?? 'No AI reason'}
            </span>
            {review.appealNotes && (
              <span style={{ display: 'block', color: 'var(--text-muted)', fontSize: 12 }}>
                Appeal: {review.appealNotes}
              </span>
            )}
          </button>
        ))}
      </div>
    </section>
  );
}

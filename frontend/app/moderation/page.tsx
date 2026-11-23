'use client';

import { useCallback, useEffect, useState } from 'react';
import {
  decideModeration,
  getModerationAccess,
  getModerationReview,
  getModerationReviews,
  type ModerationReview,
  type ModerationReviewDetail,
} from '../../lib/api';
import {
  useAuth,
  Shell,
  Spinner,
  ErrorBanner,
  accentBtn,
  ghostBtn,
  label,
} from '../../components/shared';

export default function ModerationPage() {
  const auth = useAuth();
  const [allowed, setAllowed] = useState<boolean | undefined>(undefined);
  const [reviews, setReviews] = useState<ModerationReview[]>([]);
  const [detail, setDetail] = useState<ModerationReviewDetail | null>(null);
  const [notes, setNotes] = useState('');
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [busy, setBusy] = useState(false);

  const loadQueue = useCallback(async (): Promise<void> => {
    setReviews(await getModerationReviews());
  }, []);

  useEffect(() => {
    getModerationAccess()
      .then(async (value) => {
        setAllowed(value);
        if (value) await loadQueue();
      })
      .catch((caught) =>
        setError(caught instanceof Error ? caught.message : 'Could not load moderation.'),
      );
  }, [loadQueue]);

  useEffect(() => {
    if (!allowed) return;
    const timer = window.setInterval(() => {
      if (document.visibilityState === 'visible') void loadQueue().catch(() => undefined);
    }, 6000);
    return () => window.clearInterval(timer);
  }, [allowed, loadQueue]);

  if (auth.kind !== 'ready' || allowed === undefined) return <Spinner />;

  async function open(review: ModerationReview): Promise<void> {
    setBusy(true);
    setError('');
    setNotice('');
    try {
      setDetail(await getModerationReview(review.id));
      setNotes('');
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : 'Could not load the review.');
    } finally {
      setBusy(false);
    }
  }

  async function decide(approve: boolean): Promise<void> {
    if (!detail) return;
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await decideModeration(detail.review.id, approve, notes);
      await loadQueue();
      setDetail(null);
      setNotes('');
      setNotice(approve ? 'Page approved and published.' : 'Appeal rejected.');
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : 'Could not save the decision.');
    } finally {
      setBusy(false);
    }
  }

  if (!allowed) {
    return (
      <Shell user={auth.user}>
        <h1 style={{ fontSize: 24, fontWeight: 800 }}>Moderation</h1>
        <p style={{ color: 'var(--text-muted)', marginTop: 8 }}>
          Administrator access is required. Ask an operator to grant your account the admin role.
        </p>
      </Shell>
    );
  }

  return (
    <Shell user={auth.user} wide>
      <h1 style={{ fontSize: 26, fontWeight: 800 }}>Appeal queue</h1>
      <p style={{ color: 'var(--text-muted)', fontSize: 13, margin: '4px 0 20px' }}>
        Profiles the AI rejected or could not review. AI decisions are final unless the owner
        appeals; approving here makes the published page public.
      </p>
      {error && <ErrorBanner message={error} />}
      {notice && (
        <p role="status" style={{ color: 'var(--text-muted)', fontSize: 13, marginBottom: 12 }}>
          {notice}
        </p>
      )}
      <div className="os-dashboard-grid">
        <section style={panel}>
          <h2 style={heading}>Waiting for a human decision</h2>
          {reviews.length === 0 && <p style={{ color: 'var(--text-muted)' }}>Nothing waiting.</p>}
          <div style={{ display: 'grid', gap: 8 }}>
            {reviews.map((review) => (
              <button
                key={review.id}
                onClick={() => void open(review)}
                style={{
                  textAlign: 'left',
                  background: detail?.review.id === review.id ? 'var(--surface-2)' : 'none',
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
              <div style={{ display: 'grid', gap: 10, marginTop: 12, fontSize: 14 }}>
                {detail.content.tagline && <p>{detail.content.tagline}</p>}
                {detail.content.bio && <p style={{ lineHeight: 1.55 }}>{detail.content.bio}</p>}
                {detail.content.sections.map((section) => (
                  <div key={section.id}>
                    <strong>{section.heading}</strong>
                    <p style={{ color: 'var(--text-muted)' }}>{section.body}</p>
                  </div>
                ))}
                {detail.content.lists.map((list) => (
                  <div key={list.id}>
                    <strong>{list.title}</strong>
                    <p style={{ color: 'var(--text-muted)' }}>{list.items.join(' · ')}</p>
                  </div>
                ))}
                {detail.content.facts.map((facts) => (
                  <div key={facts.id}>
                    {facts.items.map((item, index) => (
                      <p key={index} style={{ color: 'var(--text-muted)' }}>
                        {item.label}: {item.value}
                      </p>
                    ))}
                  </div>
                ))}
              </div>
              <div style={{ marginTop: 14 }}>
                <label htmlFor="moderation-notes" style={label}>
                  Notes
                </label>
                <textarea
                  id="moderation-notes"
                  value={notes}
                  onChange={(event) => setNotes(event.target.value)}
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
                <button onClick={() => void decide(true)} disabled={busy} style={accentBtn}>
                  Approve and publish
                </button>
                <button onClick={() => void decide(false)} disabled={busy} style={ghostBtn}>
                  Keep rejected
                </button>
              </div>
            </>
          )}
        </section>
      </div>
    </Shell>
  );
}

const panel = {
  background: 'var(--surface)',
  border: '1px solid var(--border)',
  borderRadius: 14,
  padding: '16px 18px',
} satisfies React.CSSProperties;

const heading = { fontSize: 15, fontWeight: 700, marginBottom: 10 } satisfies React.CSSProperties;

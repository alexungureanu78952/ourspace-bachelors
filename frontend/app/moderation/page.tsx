'use client';

import { useCallback, useEffect, useState } from 'react';
import {
  decideModeration,
  getModerationAccess,
  getModerationReview,
  getModerationReviews,
  revokeArtifact,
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
  const [revokeReason, setRevokeReason] = useState('');
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [busy, setBusy] = useState(false);
  const [revoking, setRevoking] = useState(false);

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

  async function revoke(): Promise<void> {
    if (!detail) return;
    if (
      !window.confirm(
        'Revoke this artifact? It will disappear from the public site and cannot be published again.',
      )
    ) {
      return;
    }
    setRevoking(true);
    setError('');
    setNotice('');
    try {
      await revokeArtifact(
        detail.review.artifactId,
        revokeReason.trim() || 'Revoked by an administrator.',
      );
      await loadQueue();
      setDetail(null);
      setRevokeReason('');
      setNotice('Artifact revoked. Public delivery is disabled.');
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : 'Could not revoke the artifact.');
    } finally {
      setRevoking(false);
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
                {detail.content.avatar && (
                  <div style={{ display: 'flex', gap: 10, alignItems: 'center' }}>
                    <img
                      src={`/bff/assets/${detail.content.avatar.assetId}`}
                      alt={detail.content.avatar.alt}
                      style={{
                        width: 80,
                        height: 80,
                        objectFit: 'cover',
                        borderRadius: 12,
                        border: '1px solid var(--border)',
                      }}
                    />
                    <span style={{ color: 'var(--text-muted)', fontSize: 12 }}>
                      Alt: {detail.content.avatar.alt}
                    </span>
                  </div>
                )}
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
                {(detail.content.links ?? []).length > 0 && (
                  <div>
                    <strong>Links</strong>
                    {detail.content.links.map((link) => (
                      <p
                        key={link.id}
                        style={{ color: 'var(--text-muted)', overflowWrap: 'anywhere' }}
                      >
                        {link.label}: {link.url}
                      </p>
                    ))}
                  </div>
                )}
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
              <div
                style={{
                  marginTop: 18,
                  paddingTop: 14,
                  borderTop: '1px solid var(--border)',
                  display: 'grid',
                  gap: 8,
                }}
              >
                <strong style={{ fontSize: 13 }}>Revoke the underlying artifact</strong>
                <p style={{ color: 'var(--text-muted)', fontSize: 12 }}>
                  Use this for security or abuse. Revocation is final for this artifact and removes
                  it from public delivery.
                </p>
                <input
                  aria-label="Revocation reason"
                  value={revokeReason}
                  onChange={(event) => setRevokeReason(event.target.value)}
                  maxLength={2000}
                  placeholder="Reason shown in the audit trail"
                  style={{
                    width: '100%',
                    padding: 8,
                    borderRadius: 8,
                    background: 'var(--surface-2)',
                    border: '1px solid var(--border)',
                    color: 'var(--text)',
                  }}
                />
                <button onClick={() => void revoke()} disabled={revoking} style={ghostBtn}>
                  {revoking ? 'Revoking…' : 'Revoke artifact'}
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
  borderRadius: 'var(--radius-card)',
  padding: '20px 22px',
  boxShadow: 'var(--shadow-soft)',
} satisfies React.CSSProperties;

const heading = {
  fontSize: 15,
  fontWeight: 700,
  letterSpacing: '-0.01em',
  marginBottom: 10,
} satisfies React.CSSProperties;

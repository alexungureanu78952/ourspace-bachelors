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
} from './api';
import { useAuth, Shell } from '@/features/account';
import { Spinner } from '@/shared/components/Spinner';
import { ErrorBanner } from '@/shared/components/ErrorBanner';
import { ReviewQueue } from './ReviewQueue';
import { ReviewDetail } from './ReviewDetail';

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
        <ReviewQueue
          reviews={reviews}
          selectedId={detail?.review.id ?? null}
          onOpen={(review) => void open(review)}
        />
        <ReviewDetail
          detail={detail}
          notes={notes}
          onNotesChange={setNotes}
          revokeReason={revokeReason}
          onRevokeReasonChange={setRevokeReason}
          busy={busy}
          revoking={revoking}
          onDecide={(approve) => void decide(approve)}
          onRevoke={() => void revoke()}
        />
      </div>
    </Shell>
  );
}

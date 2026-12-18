'use client';

import { useCallback, useEffect, useState } from 'react';
import {
  acceptFriendRequest,
  assetUrl,
  blockUser,
  cancelFriendRequest,
  declineFriendRequest,
  getBlocks,
  getFriends,
  getIncomingFriendRequests,
  getOutgoingFriendRequests,
  getProfileSummaries,
  GraphApiError,
  removeFriend,
  searchPeople,
  sendFriendRequest,
  unblockUser,
  type BlockItem,
  type FriendItem,
  type FriendRequestItem,
  type PersonSearchResult,
  type ProfileSummary,
  type RelationshipItem,
} from '../../lib/api';
import {
  useAuth,
  Shell,
  Spinner,
  ErrorBanner,
  FRIENDS_CHANGED_EVENT,
  accentBtn,
  ghostBtn,
  input,
  label,
} from '../../components/shared';
import { useTranslation, dateLocaleMap } from '../../lib/i18n';

type ConfirmAction = { kind: 'remove' | 'block'; accountId: string };

export default function FriendsPage() {
  const auth = useAuth();
  const { t, locale } = useTranslation();
  const f = t.friends;
  const [incoming, setIncoming] = useState<FriendRequestItem[]>([]);
  const [outgoing, setOutgoing] = useState<FriendRequestItem[]>([]);
  const [friends, setFriends] = useState<FriendItem[]>([]);
  const [blocks, setBlocks] = useState<BlockItem[]>([]);
  const [profiles, setProfiles] = useState<Record<string, ProfileSummary>>({});
  const [query, setQuery] = useState('');
  const [results, setResults] = useState<PersonSearchResult[]>([]);
  const [searchedTerm, setSearchedTerm] = useState('');
  const [searching, setSearching] = useState(false);
  const [searchError, setSearchError] = useState('');
  const [searchNonce, setSearchNonce] = useState(0);
  const [confirmAction, setConfirmAction] = useState<ConfirmAction | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  const refresh = useCallback(async () => {
    const [loadedIncoming, loadedOutgoing, loadedFriends, loadedBlocks] = await Promise.all([
      getIncomingFriendRequests(),
      getOutgoingFriendRequests(),
      getFriends(),
      getBlocks(),
    ]);
    const ownerIds = Array.from(
      new Set([
        ...loadedIncoming.map((request) => request.requesterId),
        ...loadedOutgoing.map((request) => request.addresseeId),
        ...loadedFriends.map((friend) => friend.friendId),
        ...loadedBlocks.map((block) => block.blockedId),
      ]),
    );
    let summaries: ProfileSummary[] = [];
    if (ownerIds.length > 0) {
      try {
        summaries = await getProfileSummaries(ownerIds);
      } catch {
        // Relationship actions remain usable even if the profile directory is temporarily unavailable.
        summaries = [];
      }
    }
    setIncoming(loadedIncoming);
    setOutgoing(loadedOutgoing);
    setFriends(loadedFriends);
    setBlocks(loadedBlocks);
    setProfiles(Object.fromEntries(summaries.map((summary) => [summary.ownerId, summary])));
    window.dispatchEvent(
      new CustomEvent(FRIENDS_CHANGED_EVENT, { detail: { count: loadedIncoming.length } }),
    );
  }, []);

  useEffect(() => {
    if (auth.kind !== 'ready') return;
    refresh().catch((caught) => {
      setError(caught instanceof Error ? caught.message : f.loadError);
    });
  }, [auth.kind, refresh, f.loadError]);

  useEffect(() => {
    if (auth.kind !== 'ready') return;
    const term = query.trim();
    const normalized = term.startsWith('@') ? term.slice(1).trim() : term;
    if (normalized.length < 2) {
      setResults([]);
      setSearchedTerm('');
      setSearching(false);
      setSearchError('');
      return;
    }

    let cancelled = false;
    setSearching(true);
    setSearchError('');
    setSearchedTerm('');
    setResults([]);
    const timer = window.setTimeout(() => {
      void searchPeople(term)
        .then((people) => {
          if (cancelled) return;
          setResults(people);
          setSearchedTerm(term);
          setProfiles((current) => {
            const next = { ...current };
            for (const person of people) next[person.profile.ownerId] = person.profile;
            return next;
          });
        })
        .catch(() => {
          if (cancelled) return;
          setSearchedTerm(term);
          setSearchError(f.searchFailed);
        })
        .finally(() => {
          if (!cancelled) setSearching(false);
        });
    }, 300);
    return () => {
      cancelled = true;
      window.clearTimeout(timer);
    };
  }, [query, auth.kind, searchNonce, f.searchFailed]);

  async function act(action: () => Promise<void>, success: string): Promise<void> {
    setBusy(true);
    setError('');
    setNotice('');
    setConfirmAction(null);
    try {
      await action();
      await refresh();
      setSearchNonce((value) => value + 1);
      setNotice(success);
    } catch (caught) {
      setError(actionError(caught, f));
    } finally {
      setBusy(false);
    }
  }

  const confirming = (kind: ConfirmAction['kind'], accountId: string): boolean =>
    confirmAction?.kind === kind && confirmAction.accountId === accountId;

  if (auth.kind === 'loading') return <Spinner />;
  if (auth.kind !== 'ready') return null;

  return (
    <Shell user={auth.user} wide>
      <div style={{ display: 'flex', flexDirection: 'column', gap: 20 }}>
        <header>
          <h1 style={{ fontSize: 28, fontWeight: 800 }}>{f.title}</h1>
          <p style={{ color: 'var(--text-muted)', fontSize: 14, marginTop: 6 }}>{f.subtitle}</p>
        </header>

        {error && <ErrorBanner message={error} />}
        {notice && (
          <p role="status" style={{ color: 'var(--text-muted)', fontSize: 14 }}>
            {notice}
          </p>
        )}

        <section style={panel}>
          <h2 style={heading}>{f.findPeople}</h2>
          <label htmlFor="people-search" style={label}>
            {f.searchLabel}
          </label>
          <input
            id="people-search"
            type="search"
            value={query}
            onChange={(event) => setQuery(event.target.value)}
            placeholder={f.searchPlaceholder}
            autoComplete="off"
            spellCheck={false}
            aria-describedby="people-search-hint"
            style={input}
          />
          <p id="people-search-hint" style={hint}>
            {f.searchHint}
          </p>
          {searching && (
            <p role="status" aria-live="polite" style={emptyText}>
              {f.searching}
            </p>
          )}
          {!searching && searchError && (
            <div role="alert" style={searchErrorRow}>
              <p style={{ ...emptyText, color: 'var(--error-text)' }}>{searchError}</p>
              <button
                type="button"
                style={ghostBtn}
                onClick={() => setSearchNonce((value) => value + 1)}
              >
                {f.retry}
              </button>
            </div>
          )}
          {!searching && !searchError && searchedTerm && results.length === 0 && (
            <p role="status" aria-live="polite" style={emptyText}>
              {f.noResults}
            </p>
          )}
          {results.length > 0 && (
            <ul style={{ ...list, marginTop: 14 }} aria-label={f.findPeople}>
              {results.map((result) => (
                <SearchResultRow
                  key={result.profile.ownerId}
                  result={result}
                  busy={busy}
                  t={f}
                  confirming={confirming('block', result.profile.ownerId)}
                  onSend={() =>
                    void act(() => sendFriendRequest(result.profile.ownerId), f.requestSent)
                  }
                  onAccept={(requestId) =>
                    void act(() => acceptFriendRequest(requestId), f.accepted)
                  }
                  onDecline={(requestId) =>
                    void act(() => declineFriendRequest(requestId), f.declined)
                  }
                  onCancel={(requestId) =>
                    void act(() => cancelFriendRequest(requestId), f.cancelled)
                  }
                  onBlock={() =>
                    setConfirmAction({ kind: 'block', accountId: result.profile.ownerId })
                  }
                  onConfirmBlock={() =>
                    void act(() => blockUser(result.profile.ownerId), f.blocked)
                  }
                  onUnblock={() => void act(() => unblockUser(result.profile.ownerId), f.unblocked)}
                  onCancelConfirm={() => setConfirmAction(null)}
                />
              ))}
            </ul>
          )}
        </section>

        <div className="os-dashboard-grid">
          <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
            <section style={panel}>
              <h2 style={heading}>{f.incoming}</h2>
              {incoming.length === 0 ? (
                <p style={emptyText}>{f.empty}</p>
              ) : (
                <ul style={list}>
                  {incoming.map((request) => (
                    <li key={request.id} style={row}>
                      <PersonLine
                        profile={profiles[request.requesterId]}
                        unknownLabel={f.unknownPerson}
                      />
                      <div style={actions}>
                        <button
                          type="button"
                          disabled={busy}
                          style={ghostBtn}
                          onClick={() =>
                            void act(() => acceptFriendRequest(request.id), f.accepted)
                          }
                        >
                          {f.accept}
                        </button>
                        <button
                          type="button"
                          disabled={busy}
                          style={ghostBtn}
                          onClick={() =>
                            void act(() => declineFriendRequest(request.id), f.declined)
                          }
                        >
                          {f.decline}
                        </button>
                      </div>
                    </li>
                  ))}
                </ul>
              )}
            </section>

            <section style={panel}>
              <h2 style={heading}>{f.outgoing}</h2>
              {outgoing.length === 0 ? (
                <p style={emptyText}>{f.empty}</p>
              ) : (
                <ul style={list}>
                  {outgoing.map((request) => (
                    <li key={request.id} style={row}>
                      <PersonLine
                        profile={profiles[request.addresseeId]}
                        unknownLabel={f.unknownPerson}
                      />
                      <button
                        type="button"
                        disabled={busy}
                        style={ghostBtn}
                        onClick={() => void act(() => cancelFriendRequest(request.id), f.cancelled)}
                      >
                        {f.cancel}
                      </button>
                    </li>
                  ))}
                </ul>
              )}
            </section>
          </div>

          <aside style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
            <section style={panel}>
              <h2 style={heading}>{f.friendsList}</h2>
              {friends.length === 0 ? (
                <p style={emptyText}>{f.empty}</p>
              ) : (
                <ul style={list}>
                  {friends.map((friend) => (
                    <li key={friend.friendshipId} style={row}>
                      <PersonLine
                        profile={profiles[friend.friendId]}
                        unknownLabel={f.unknownPerson}
                        meta={`${f.since} ${new Date(friend.since).toLocaleDateString(
                          dateLocaleMap[locale],
                        )}`}
                      />
                      {confirming('remove', friend.friendId) ? (
                        <div style={actions}>
                          <span style={confirmText}>{f.confirmRemove}</span>
                          <button
                            type="button"
                            disabled={busy}
                            style={dangerBtn}
                            onClick={() => void act(() => removeFriend(friend.friendId), f.removed)}
                          >
                            {f.confirm}
                          </button>
                          <button
                            type="button"
                            disabled={busy}
                            style={ghostBtn}
                            onClick={() => setConfirmAction(null)}
                          >
                            {f.cancel}
                          </button>
                        </div>
                      ) : confirming('block', friend.friendId) ? (
                        <div style={actions}>
                          <span style={confirmText}>{f.confirmBlock}</span>
                          <button
                            type="button"
                            disabled={busy}
                            style={dangerBtn}
                            onClick={() => void act(() => blockUser(friend.friendId), f.blocked)}
                          >
                            {f.confirm}
                          </button>
                          <button
                            type="button"
                            disabled={busy}
                            style={ghostBtn}
                            onClick={() => setConfirmAction(null)}
                          >
                            {f.cancel}
                          </button>
                        </div>
                      ) : (
                        <div style={actions}>
                          <button
                            type="button"
                            disabled={busy}
                            style={ghostBtn}
                            onClick={() =>
                              setConfirmAction({ kind: 'remove', accountId: friend.friendId })
                            }
                          >
                            {f.remove}
                          </button>
                          <button
                            type="button"
                            disabled={busy}
                            style={ghostBtn}
                            onClick={() =>
                              setConfirmAction({ kind: 'block', accountId: friend.friendId })
                            }
                          >
                            {f.block}
                          </button>
                        </div>
                      )}
                    </li>
                  ))}
                </ul>
              )}
            </section>

            <section style={panel}>
              <h2 style={heading}>{f.blocks}</h2>
              <p style={{ ...emptyText, marginBottom: 10 }}>{f.blockHint}</p>
              {blocks.length === 0 ? (
                <p style={emptyText}>{f.empty}</p>
              ) : (
                <ul style={list}>
                  {blocks.map((block) => (
                    <li key={block.blockId} style={row}>
                      <PersonLine
                        profile={profiles[block.blockedId]}
                        unknownLabel={f.unknownPerson}
                        meta={`${f.since} ${new Date(block.since).toLocaleDateString(
                          dateLocaleMap[locale],
                        )}`}
                      />
                      <button
                        type="button"
                        disabled={busy}
                        style={ghostBtn}
                        onClick={() => void act(() => unblockUser(block.blockedId), f.unblocked)}
                      >
                        {f.unblock}
                      </button>
                    </li>
                  ))}
                </ul>
              )}
            </section>
          </aside>
        </div>
      </div>
    </Shell>
  );
}

function actionError(
  caught: unknown,
  t: ReturnType<typeof useTranslation>['t']['friends'],
): string {
  if (caught instanceof GraphApiError) {
    if (caught.status === 403) return t.interactionBlocked;
    if (caught.status === 404) return t.targetUnavailable;
    if (caught.status === 409) return t.requestChanged;
  }
  return t.actionFailed;
}

function SearchResultRow({
  result,
  busy,
  t,
  confirming,
  onSend,
  onAccept,
  onDecline,
  onCancel,
  onBlock,
  onConfirmBlock,
  onUnblock,
  onCancelConfirm,
}: {
  result: PersonSearchResult;
  busy: boolean;
  t: ReturnType<typeof useTranslation>['t']['friends'];
  confirming: boolean;
  onSend: () => void;
  onAccept: (requestId: string) => void;
  onDecline: (requestId: string) => void;
  onCancel: (requestId: string) => void;
  onBlock: () => void;
  onConfirmBlock: () => void;
  onUnblock: () => void;
  onCancelConfirm: () => void;
}) {
  const { profile, relationship } = result;
  return (
    <li style={row}>
      <PersonLine profile={profile} unknownLabel={t.unknownPerson} />
      {confirming && !relationship.blockedByMe ? (
        <div style={actions}>
          <span style={confirmText}>{t.confirmBlock}</span>
          <button type="button" disabled={busy} style={dangerBtn} onClick={onConfirmBlock}>
            {t.confirm}
          </button>
          <button type="button" disabled={busy} style={ghostBtn} onClick={onCancelConfirm}>
            {t.cancel}
          </button>
        </div>
      ) : (
        <div style={actions}>
          <RelationshipAction
            relationship={relationship}
            busy={busy}
            t={t}
            onSend={onSend}
            onAccept={onAccept}
            onDecline={onDecline}
            onCancel={onCancel}
            onUnblock={onUnblock}
          />
          {!relationship.blockedByMe && (
            <button type="button" disabled={busy} style={ghostBtn} onClick={onBlock}>
              {t.block}
            </button>
          )}
        </div>
      )}
    </li>
  );
}

function RelationshipAction({
  relationship,
  busy,
  t,
  onSend,
  onAccept,
  onDecline,
  onCancel,
  onUnblock,
}: {
  relationship: RelationshipItem;
  busy: boolean;
  t: ReturnType<typeof useTranslation>['t']['friends'];
  onSend: () => void;
  onAccept: (requestId: string) => void;
  onDecline: (requestId: string) => void;
  onCancel: (requestId: string) => void;
  onUnblock: () => void;
}) {
  if (relationship.blockedByMe) {
    return (
      <button type="button" disabled={busy} style={ghostBtn} onClick={onUnblock}>
        {t.unblock}
      </button>
    );
  }
  if (relationship.isFriend) {
    return <span style={badge}>{t.friendsBadge}</span>;
  }
  if (relationship.pendingIncoming && relationship.pendingRequestId) {
    return (
      <>
        <button
          type="button"
          disabled={busy}
          style={accentBtn}
          onClick={() => onAccept(relationship.pendingRequestId!)}
        >
          {t.accept}
        </button>
        <button
          type="button"
          disabled={busy}
          style={ghostBtn}
          onClick={() => onDecline(relationship.pendingRequestId!)}
        >
          {t.decline}
        </button>
      </>
    );
  }
  if (relationship.pendingOutgoing && relationship.pendingRequestId) {
    return (
      <>
        <span style={badge}>{t.requested}</span>
        <button
          type="button"
          disabled={busy}
          style={ghostBtn}
          onClick={() => onCancel(relationship.pendingRequestId!)}
        >
          {t.cancel}
        </button>
      </>
    );
  }
  if (relationship.pendingIncoming) return <span style={badge}>{t.incomingRequest}</span>;
  if (relationship.pendingOutgoing) return <span style={badge}>{t.requested}</span>;
  return (
    <button type="button" disabled={busy} style={accentBtn} onClick={onSend}>
      {busy ? t.sending : t.addFriend}
    </button>
  );
}

function PersonLine({
  profile,
  unknownLabel,
  meta,
}: {
  profile?: ProfileSummary;
  unknownLabel: string;
  meta?: string;
}) {
  const displayName = profile?.displayName ?? unknownLabel;
  const initial = displayName.trim().charAt(0).toUpperCase() || '?';
  return (
    <div style={person}>
      {profile?.avatarAssetId ? (
        <img src={assetUrl(profile.avatarAssetId)} alt="" style={avatar} />
      ) : (
        <span style={avatarFallback} aria-hidden="true">
          {initial}
        </span>
      )}
      <div style={personText}>
        <strong style={name}>{displayName}</strong>
        {profile && <span style={handleText}>@{profile.handle}</span>}
        {meta && <span style={metaText}>{meta}</span>}
      </div>
    </div>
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

const hint = {
  color: 'var(--text-faint)',
  fontSize: 12,
  marginTop: 6,
} satisfies React.CSSProperties;

const searchErrorRow = {
  display: 'flex',
  alignItems: 'center',
  justifyContent: 'space-between',
  gap: 10,
  flexWrap: 'wrap',
  marginTop: 10,
} satisfies React.CSSProperties;

const list = { listStyle: 'none', display: 'grid', gap: 10 } satisfies React.CSSProperties;
const row = {
  display: 'flex',
  justifyContent: 'space-between',
  alignItems: 'center',
  gap: 10,
  flexWrap: 'wrap',
  padding: '10px 12px',
  border: '1px solid var(--border)',
  borderRadius: 8,
} satisfies React.CSSProperties;
const actions = {
  display: 'flex',
  gap: 8,
  flexWrap: 'wrap',
  alignItems: 'center',
} satisfies React.CSSProperties;
const emptyText = { color: 'var(--text-muted)', fontSize: 13 } satisfies React.CSSProperties;
const confirmText = {
  color: 'var(--text-muted)',
  fontSize: 12,
  maxWidth: 320,
} satisfies React.CSSProperties;
const person = {
  display: 'flex',
  alignItems: 'center',
  gap: 10,
  minWidth: 0,
  flex: '1 1 190px',
} satisfies React.CSSProperties;
const avatar = {
  width: 36,
  height: 36,
  borderRadius: '50%',
  objectFit: 'cover',
  border: '1px solid var(--border)',
  flex: '0 0 auto',
} satisfies React.CSSProperties;
const avatarFallback = {
  width: 36,
  height: 36,
  borderRadius: '50%',
  border: '1px solid var(--border)',
  background: 'var(--surface-2)',
  color: 'var(--text-muted)',
  display: 'inline-flex',
  alignItems: 'center',
  justifyContent: 'center',
  fontWeight: 700,
  fontSize: 14,
  flex: '0 0 auto',
} satisfies React.CSSProperties;
const personText = { display: 'grid', minWidth: 0 } satisfies React.CSSProperties;
const name = {
  fontSize: 14,
  overflow: 'hidden',
  textOverflow: 'ellipsis',
  whiteSpace: 'nowrap',
} satisfies React.CSSProperties;
const handleText = {
  color: 'var(--text-muted)',
  fontSize: 12,
  overflow: 'hidden',
  textOverflow: 'ellipsis',
  whiteSpace: 'nowrap',
} satisfies React.CSSProperties;
const metaText = {
  color: 'var(--text-faint)',
  fontSize: 11,
  marginTop: 2,
} satisfies React.CSSProperties;
const badge = {
  display: 'inline-flex',
  alignItems: 'center',
  padding: '5px 10px',
  borderRadius: 'var(--radius-pill)',
  background: 'var(--surface-2)',
  color: 'var(--text-muted)',
  fontSize: 12,
  fontWeight: 600,
} satisfies React.CSSProperties;
const dangerBtn = {
  ...ghostBtn,
  borderColor: 'var(--error-border)',
  color: 'var(--error-text)',
} satisfies React.CSSProperties;

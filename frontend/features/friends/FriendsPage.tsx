'use client';

import { useCallback, useEffect, useState } from 'react';
import {
  acceptFriendRequest,
  blockUser,
  cancelFriendRequest,
  declineFriendRequest,
  getBlocks,
  getFriends,
  getIncomingFriendRequests,
  getOutgoingFriendRequests,
  getProfileSummaries,
  removeFriend,
  searchPeople,
  sendFriendRequest,
  unblockUser,
  type BlockItem,
  type FriendItem,
  type FriendRequestItem,
  type PersonSearchResult,
  type ProfileSummary,
} from './api';
import { FRIENDS_CHANGED_EVENT } from './friendEvents';
import { actionError, type ConfirmAction } from './model';
import { useAuth, Shell } from '@/features/account';
import { Spinner } from '@/shared/components/Spinner';
import { ErrorBanner } from '@/shared/components/ErrorBanner';
import { useTranslation } from '@/shared/i18n';
import { FriendSearch } from './FriendSearch';
import { IncomingRequests } from './IncomingRequests';
import { OutgoingRequests } from './OutgoingRequests';
import { FriendsList } from './FriendsList';
import { BlocksList } from './BlocksList';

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

        <FriendSearch
          t={f}
          query={query}
          onQueryChange={setQuery}
          searching={searching}
          searchError={searchError}
          searchedTerm={searchedTerm}
          results={results}
          onRetry={() => setSearchNonce((value) => value + 1)}
          busy={busy}
          confirmAction={confirmAction}
          onSend={(ownerId) => void act(() => sendFriendRequest(ownerId), f.requestSent)}
          onAccept={(requestId) => void act(() => acceptFriendRequest(requestId), f.accepted)}
          onDecline={(requestId) => void act(() => declineFriendRequest(requestId), f.declined)}
          onCancel={(requestId) => void act(() => cancelFriendRequest(requestId), f.cancelled)}
          onBlock={(ownerId) => setConfirmAction({ kind: 'block', accountId: ownerId })}
          onConfirmBlock={(ownerId) => void act(() => blockUser(ownerId), f.blocked)}
          onUnblock={(ownerId) => void act(() => unblockUser(ownerId), f.unblocked)}
          onCancelConfirm={() => setConfirmAction(null)}
        />

        <div className="os-dashboard-grid">
          <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
            <IncomingRequests
              t={f}
              incoming={incoming}
              profiles={profiles}
              busy={busy}
              onAccept={(requestId) => void act(() => acceptFriendRequest(requestId), f.accepted)}
              onDecline={(requestId) => void act(() => declineFriendRequest(requestId), f.declined)}
            />

            <OutgoingRequests
              t={f}
              outgoing={outgoing}
              profiles={profiles}
              busy={busy}
              onCancel={(requestId) => void act(() => cancelFriendRequest(requestId), f.cancelled)}
            />
          </div>

          <aside style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
            <FriendsList
              t={f}
              locale={locale}
              friends={friends}
              profiles={profiles}
              busy={busy}
              confirmAction={confirmAction}
              onConfirmAction={setConfirmAction}
              onConfirmRemove={(friendId) => void act(() => removeFriend(friendId), f.removed)}
              onConfirmBlock={(friendId) => void act(() => blockUser(friendId), f.blocked)}
              onCancelConfirm={() => setConfirmAction(null)}
            />

            <BlocksList
              t={f}
              locale={locale}
              blocks={blocks}
              profiles={profiles}
              busy={busy}
              onUnblock={(blockedId) => void act(() => unblockUser(blockedId), f.unblocked)}
            />
          </aside>
        </div>
      </div>
    </Shell>
  );
}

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
  removeFriend,
  sendFriendRequest,
  unblockUser,
  type BlockItem,
  type FriendItem,
  type FriendRequestItem,
} from '../../lib/api';
import {
  useAuth,
  Shell,
  Spinner,
  ErrorBanner,
  accentBtn,
  ghostBtn,
  input,
  label,
} from '../../components/shared';
import { useTranslation, dateLocaleMap } from '../../lib/i18n';

const UUID_PATTERN = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export default function FriendsPage() {
  const auth = useAuth();
  const { t, locale } = useTranslation();
  const f = t.friends;
  const [incoming, setIncoming] = useState<FriendRequestItem[]>([]);
  const [outgoing, setOutgoing] = useState<FriendRequestItem[]>([]);
  const [friends, setFriends] = useState<FriendItem[]>([]);
  const [blocks, setBlocks] = useState<BlockItem[]>([]);
  const [accountId, setAccountId] = useState('');
  const [blockAccountId, setBlockAccountId] = useState('');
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
    setIncoming(loadedIncoming);
    setOutgoing(loadedOutgoing);
    setFriends(loadedFriends);
    setBlocks(loadedBlocks);
  }, []);

  useEffect(() => {
    if (auth.kind !== 'ready') return;
    refresh().catch((caught) => {
      setError(caught instanceof Error ? caught.message : f.loadError);
    });
  }, [auth.kind, refresh, f.loadError]);

  async function act(action: () => Promise<void>, success: string): Promise<void> {
    setBusy(true);
    setError('');
    setNotice('');
    try {
      await action();
      await refresh();
      setNotice(success);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : f.loadError);
    } finally {
      setBusy(false);
    }
  }

  function submitRequest(event: React.FormEvent): void {
    event.preventDefault();
    const target = accountId.trim();
    if (!UUID_PATTERN.test(target)) {
      setError(f.invalidAccount);
      setNotice('');
      return;
    }
    void act(async () => {
      await sendFriendRequest(target);
      setAccountId('');
    }, f.requestSent);
  }

  function submitBlock(event: React.FormEvent): void {
    event.preventDefault();
    const target = blockAccountId.trim();
    if (!UUID_PATTERN.test(target)) {
      setError(f.invalidAccount);
      setNotice('');
      return;
    }
    void act(async () => {
      await blockUser(target);
      setBlockAccountId('');
    }, f.blocked);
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

        <div className="os-dashboard-grid">
          <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
            <section style={panel}>
              <h2 style={heading}>{f.send}</h2>
              <form
                onSubmit={submitRequest}
                style={{ display: 'flex', gap: 8, alignItems: 'flex-end', flexWrap: 'wrap' }}
              >
                <div style={{ flex: 1, minWidth: 220 }}>
                  <label htmlFor="friend-account-id" style={label}>
                    {f.accountId}
                  </label>
                  <input
                    id="friend-account-id"
                    value={accountId}
                    onChange={(event) => setAccountId(event.target.value)}
                    placeholder={f.accountIdPlaceholder}
                    autoComplete="off"
                    spellCheck={false}
                    style={input}
                  />
                </div>
                <button type="submit" disabled={busy} style={accentBtn}>
                  {busy ? f.sending : f.send}
                </button>
              </form>
            </section>

            <section style={panel}>
              <h2 style={heading}>{f.incoming}</h2>
              {incoming.length === 0 ? (
                <p style={emptyText}>{f.empty}</p>
              ) : (
                <ul style={list}>
                  {incoming.map((request) => (
                    <li key={request.id} style={row}>
                      <AccountChip accountId={request.requesterId} />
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
                      <AccountChip accountId={request.addresseeId} />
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
                      <div>
                        <AccountChip accountId={friend.friendId} />
                        <span style={meta}>
                          {f.since}{' '}
                          {new Date(friend.since).toLocaleDateString(dateLocaleMap[locale])}
                        </span>
                      </div>
                      <div style={actions}>
                        <button
                          type="button"
                          disabled={busy}
                          style={ghostBtn}
                          onClick={() => void act(() => removeFriend(friend.friendId), f.removed)}
                        >
                          {f.remove}
                        </button>
                        <button
                          type="button"
                          disabled={busy}
                          style={ghostBtn}
                          onClick={() => void act(() => blockUser(friend.friendId), f.blocked)}
                        >
                          {f.block}
                        </button>
                      </div>
                    </li>
                  ))}
                </ul>
              )}
            </section>

            <section style={panel}>
              <h2 style={heading}>{f.blockTitle}</h2>
              <p style={{ ...emptyText, marginBottom: 10 }}>{f.blockHint}</p>
              <form
                onSubmit={submitBlock}
                style={{
                  display: 'flex',
                  gap: 8,
                  alignItems: 'flex-end',
                  flexWrap: 'wrap',
                  marginBottom: 14,
                }}
              >
                <div style={{ flex: 1, minWidth: 180 }}>
                  <label htmlFor="block-account-id" style={label}>
                    {f.accountId}
                  </label>
                  <input
                    id="block-account-id"
                    value={blockAccountId}
                    onChange={(event) => setBlockAccountId(event.target.value)}
                    placeholder={f.accountIdPlaceholder}
                    autoComplete="off"
                    spellCheck={false}
                    style={input}
                  />
                </div>
                <button type="submit" disabled={busy} style={ghostBtn}>
                  {f.block}
                </button>
              </form>
              <h2 style={heading}>{f.blocks}</h2>
              {blocks.length === 0 ? (
                <p style={emptyText}>{f.empty}</p>
              ) : (
                <ul style={list}>
                  {blocks.map((block) => (
                    <li key={block.blockId} style={row}>
                      <div>
                        <AccountChip accountId={block.blockedId} />
                        <span style={meta}>
                          {f.since}{' '}
                          {new Date(block.since).toLocaleDateString(dateLocaleMap[locale])}
                        </span>
                      </div>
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

function AccountChip({ accountId }: { accountId: string }) {
  return (
    <code
      style={{
        fontSize: 12,
        color: 'var(--text-muted)',
        fontFamily: 'var(--font-mono)',
        overflowWrap: 'anywhere',
      }}
    >
      {accountId}
    </code>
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
const actions = { display: 'flex', gap: 8, flexWrap: 'wrap' } satisfies React.CSSProperties;
const emptyText = { color: 'var(--text-muted)', fontSize: 13 } satisfies React.CSSProperties;
const meta = {
  display: 'block',
  color: 'var(--text-faint)',
  fontSize: 11,
  marginTop: 3,
} satisfies React.CSSProperties;

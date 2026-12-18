'use client';

import { dateLocaleMap, type Locale, type Translations } from '@/shared/i18n';
import { ghostBtn } from '@/shared/components/styles';
import type { FriendItem, ProfileSummary } from './api';
import type { ConfirmAction } from './model';
import { actions, confirmText, dangerBtn, emptyText, heading, list, panel, row } from './styles';
import { PersonLine } from './PersonLine';

export function FriendsList({
  t,
  locale,
  friends,
  profiles,
  busy,
  confirmAction,
  onConfirmAction,
  onConfirmRemove,
  onConfirmBlock,
  onCancelConfirm,
}: {
  t: Translations['friends'];
  locale: Locale;
  friends: FriendItem[];
  profiles: Record<string, ProfileSummary>;
  busy: boolean;
  confirmAction: ConfirmAction | null;
  onConfirmAction: (action: ConfirmAction) => void;
  onConfirmRemove: (friendId: string) => void;
  onConfirmBlock: (friendId: string) => void;
  onCancelConfirm: () => void;
}) {
  const confirming = (kind: ConfirmAction['kind'], accountId: string): boolean =>
    confirmAction?.kind === kind && confirmAction.accountId === accountId;
  return (
    <section style={panel}>
      <h2 style={heading}>{t.friendsList}</h2>
      {friends.length === 0 ? (
        <p style={emptyText}>{t.empty}</p>
      ) : (
        <ul style={list}>
          {friends.map((friend) => (
            <li key={friend.friendshipId} style={row}>
              <PersonLine
                profile={profiles[friend.friendId]}
                unknownLabel={t.unknownPerson}
                meta={`${t.since} ${new Date(friend.since).toLocaleDateString(dateLocaleMap[locale])}`}
              />
              {confirming('remove', friend.friendId) ? (
                <div style={actions}>
                  <span style={confirmText}>{t.confirmRemove}</span>
                  <button
                    type="button"
                    disabled={busy}
                    style={dangerBtn}
                    onClick={() => onConfirmRemove(friend.friendId)}
                  >
                    {t.confirm}
                  </button>
                  <button type="button" disabled={busy} style={ghostBtn} onClick={onCancelConfirm}>
                    {t.cancel}
                  </button>
                </div>
              ) : confirming('block', friend.friendId) ? (
                <div style={actions}>
                  <span style={confirmText}>{t.confirmBlock}</span>
                  <button
                    type="button"
                    disabled={busy}
                    style={dangerBtn}
                    onClick={() => onConfirmBlock(friend.friendId)}
                  >
                    {t.confirm}
                  </button>
                  <button type="button" disabled={busy} style={ghostBtn} onClick={onCancelConfirm}>
                    {t.cancel}
                  </button>
                </div>
              ) : (
                <div style={actions}>
                  <button
                    type="button"
                    disabled={busy}
                    style={ghostBtn}
                    onClick={() => onConfirmAction({ kind: 'remove', accountId: friend.friendId })}
                  >
                    {t.remove}
                  </button>
                  <button
                    type="button"
                    disabled={busy}
                    style={ghostBtn}
                    onClick={() => onConfirmAction({ kind: 'block', accountId: friend.friendId })}
                  >
                    {t.block}
                  </button>
                </div>
              )}
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

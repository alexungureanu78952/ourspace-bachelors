'use client';

import type { Translations } from '@/shared/i18n';
import { ghostBtn } from '@/shared/components/styles';
import type { PersonSearchResult } from './api';
import { actions, confirmText, dangerBtn, row } from './styles';
import { PersonLine } from './PersonLine';
import { RelationshipAction } from './RelationshipAction';

export function SearchResultRow({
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
  t: Translations['friends'];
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

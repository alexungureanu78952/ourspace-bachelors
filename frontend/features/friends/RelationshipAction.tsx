'use client';

import type { Translations } from '@/shared/i18n';
import { accentBtn, ghostBtn } from '@/shared/components/styles';
import type { RelationshipItem } from './api';
import { badge } from './styles';

export function RelationshipAction({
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
  t: Translations['friends'];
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

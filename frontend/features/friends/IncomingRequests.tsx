'use client';

import type { Translations } from '@/shared/i18n';
import { ghostBtn } from '@/shared/components/styles';
import type { FriendRequestItem, ProfileSummary } from './api';
import { actions, emptyText, heading, list, panel, row } from './styles';
import { PersonLine } from './PersonLine';

export function IncomingRequests({
  t,
  incoming,
  profiles,
  busy,
  onAccept,
  onDecline,
}: {
  t: Translations['friends'];
  incoming: FriendRequestItem[];
  profiles: Record<string, ProfileSummary>;
  busy: boolean;
  onAccept: (requestId: string) => void;
  onDecline: (requestId: string) => void;
}) {
  return (
    <section style={panel}>
      <h2 style={heading}>{t.incoming}</h2>
      {incoming.length === 0 ? (
        <p style={emptyText}>{t.empty}</p>
      ) : (
        <ul style={list}>
          {incoming.map((request) => (
            <li key={request.id} style={row}>
              <PersonLine profile={profiles[request.requesterId]} unknownLabel={t.unknownPerson} />
              <div style={actions}>
                <button
                  type="button"
                  disabled={busy}
                  style={ghostBtn}
                  onClick={() => onAccept(request.id)}
                >
                  {t.accept}
                </button>
                <button
                  type="button"
                  disabled={busy}
                  style={ghostBtn}
                  onClick={() => onDecline(request.id)}
                >
                  {t.decline}
                </button>
              </div>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

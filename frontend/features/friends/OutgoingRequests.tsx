'use client';

import type { Translations } from '@/shared/i18n';
import { ghostBtn } from '@/shared/components/styles';
import type { FriendRequestItem, ProfileSummary } from './api';
import { emptyText, heading, list, panel, row } from './styles';
import { PersonLine } from './PersonLine';

export function OutgoingRequests({
  t,
  outgoing,
  profiles,
  busy,
  onCancel,
}: {
  t: Translations['friends'];
  outgoing: FriendRequestItem[];
  profiles: Record<string, ProfileSummary>;
  busy: boolean;
  onCancel: (requestId: string) => void;
}) {
  return (
    <section style={panel}>
      <h2 style={heading}>{t.outgoing}</h2>
      {outgoing.length === 0 ? (
        <p style={emptyText}>{t.empty}</p>
      ) : (
        <ul style={list}>
          {outgoing.map((request) => (
            <li key={request.id} style={row}>
              <PersonLine profile={profiles[request.addresseeId]} unknownLabel={t.unknownPerson} />
              <button
                type="button"
                disabled={busy}
                style={ghostBtn}
                onClick={() => onCancel(request.id)}
              >
                {t.cancel}
              </button>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

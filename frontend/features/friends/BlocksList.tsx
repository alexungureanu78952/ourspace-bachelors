'use client';

import { dateLocaleMap, type Locale, type Translations } from '@/shared/i18n';
import { ghostBtn } from '@/shared/components/styles';
import type { BlockItem, ProfileSummary } from './api';
import { emptyText, heading, list, panel, row } from './styles';
import { PersonLine } from './PersonLine';

export function BlocksList({
  t,
  locale,
  blocks,
  profiles,
  busy,
  onUnblock,
}: {
  t: Translations['friends'];
  locale: Locale;
  blocks: BlockItem[];
  profiles: Record<string, ProfileSummary>;
  busy: boolean;
  onUnblock: (blockedId: string) => void;
}) {
  return (
    <section style={panel}>
      <h2 style={heading}>{t.blocks}</h2>
      <p style={{ ...emptyText, marginBottom: 10 }}>{t.blockHint}</p>
      {blocks.length === 0 ? (
        <p style={emptyText}>{t.empty}</p>
      ) : (
        <ul style={list}>
          {blocks.map((block) => (
            <li key={block.blockId} style={row}>
              <PersonLine
                profile={profiles[block.blockedId]}
                unknownLabel={t.unknownPerson}
                meta={`${t.since} ${new Date(block.since).toLocaleDateString(dateLocaleMap[locale])}`}
              />
              <button
                type="button"
                disabled={busy}
                style={ghostBtn}
                onClick={() => onUnblock(block.blockedId)}
              >
                {t.unblock}
              </button>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

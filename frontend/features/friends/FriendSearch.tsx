'use client';

import type { Translations } from '@/shared/i18n';
import { ghostBtn, input, label } from '@/shared/components/styles';
import type { PersonSearchResult } from './api';
import type { ConfirmAction } from './model';
import { emptyText, hint, list, panel, searchErrorRow, heading } from './styles';
import { SearchResultRow } from './SearchResultRow';

export function FriendSearch({
  t,
  query,
  onQueryChange,
  searching,
  searchError,
  searchedTerm,
  results,
  onRetry,
  busy,
  confirmAction,
  onSend,
  onAccept,
  onDecline,
  onCancel,
  onBlock,
  onConfirmBlock,
  onUnblock,
  onCancelConfirm,
}: {
  t: Translations['friends'];
  query: string;
  onQueryChange: (value: string) => void;
  searching: boolean;
  searchError: string;
  searchedTerm: string;
  results: PersonSearchResult[];
  onRetry: () => void;
  busy: boolean;
  confirmAction: ConfirmAction | null;
  onSend: (ownerId: string) => void;
  onAccept: (requestId: string) => void;
  onDecline: (requestId: string) => void;
  onCancel: (requestId: string) => void;
  onBlock: (ownerId: string) => void;
  onConfirmBlock: (ownerId: string) => void;
  onUnblock: (ownerId: string) => void;
  onCancelConfirm: () => void;
}) {
  const f = t;
  return (
    <section style={panel}>
      <h2 style={heading}>{f.findPeople}</h2>
      <label htmlFor="people-search" style={label}>
        {f.searchLabel}
      </label>
      <input
        id="people-search"
        type="search"
        value={query}
        onChange={(event) => onQueryChange(event.target.value)}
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
          <button type="button" style={ghostBtn} onClick={onRetry}>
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
              confirming={
                confirmAction?.kind === 'block' &&
                confirmAction.accountId === result.profile.ownerId
              }
              onSend={() => onSend(result.profile.ownerId)}
              onAccept={onAccept}
              onDecline={onDecline}
              onCancel={onCancel}
              onBlock={() => onBlock(result.profile.ownerId)}
              onConfirmBlock={() => onConfirmBlock(result.profile.ownerId)}
              onUnblock={() => onUnblock(result.profile.ownerId)}
              onCancelConfirm={onCancelConfirm}
            />
          ))}
        </ul>
      )}
    </section>
  );
}

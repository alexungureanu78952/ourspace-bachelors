'use client';

import { ghostBtn } from '@/shared/components/styles';

export function RevokeArtifactForm({
  reason,
  onReasonChange,
  revoking,
  onRevoke,
}: {
  reason: string;
  onReasonChange: (reason: string) => void;
  revoking: boolean;
  onRevoke: () => void;
}) {
  return (
    <div
      style={{
        marginTop: 18,
        paddingTop: 14,
        borderTop: '1px solid var(--border)',
        display: 'grid',
        gap: 8,
      }}
    >
      <strong style={{ fontSize: 13 }}>Revoke the underlying artifact</strong>
      <p style={{ color: 'var(--text-muted)', fontSize: 12 }}>
        Use this for security or abuse. Revocation is final for this artifact and removes it from
        public delivery.
      </p>
      <input
        aria-label="Revocation reason"
        value={reason}
        onChange={(event) => onReasonChange(event.target.value)}
        maxLength={2000}
        placeholder="Reason shown in the audit trail"
        style={{
          width: '100%',
          padding: 8,
          borderRadius: 8,
          background: 'var(--surface-2)',
          border: '1px solid var(--border)',
          color: 'var(--text)',
        }}
      />
      <button onClick={onRevoke} disabled={revoking} style={ghostBtn}>
        {revoking ? 'Revoking…' : 'Revoke artifact'}
      </button>
    </div>
  );
}

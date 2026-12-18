export function ErrorBanner({ message }: { message: string }) {
  return (
    <div
      role="alert"
      style={{
        background: 'var(--error-bg)',
        border: '1px solid var(--error-border)',
        color: 'var(--error-text)',
        borderRadius: 'var(--radius-control)',
        padding: '13px 16px',
        marginBottom: 28,
        fontSize: 14,
      }}
    >
      {message}
    </div>
  );
}

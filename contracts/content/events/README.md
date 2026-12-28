# Content event contracts (v1)

Machine-readable fixtures for the integration events published by `services/content` on the durable topic exchange
`ourspace.content`. Narrative behavior is in [docs/CONTENT.md](../../../docs/CONTENT.md); `ContentEventContractTests`
validates envelopes and payloads emitted by real API operations against these files.

## Compatibility rules

- JSON is UTF-8, camelCase. UUIDs are GUID strings; timestamps are UTC ISO-8601.
- All v1 events share envelope `schemaVersion: 1` and `producer: "content"`.
- `aggregateId` is the post ID. `aggregateVersion` equals the post's `version` after the transaction (create is 1;
  every edit, audience change, delete or moderation change increments it).
- Payloads never contain post body/title text, media bytes or report details; consumers hydrate current content
  through the authorized internal Content contract and must re-check live visibility before serving.
- Adding an optional payload field within v1 is a contract change: update schema, producer and consumers together.
  Breaking changes require a new `.v2` event type; never reinterpret a v1 payload.
- Consumers must deduplicate by `eventId`, ignore non-newer `aggregateVersion` for the same post, and acknowledge only
  after atomically committing inbox state and projection state.
- Outbox replay (`--replay-outbox`) publishes retained rows again without changing processed state; consumers must
  tolerate duplicates and out-of-order delivery across aggregates.
- `content.post-moderated.v1` is reserved for phase C3; its fixture is added with that implementation.

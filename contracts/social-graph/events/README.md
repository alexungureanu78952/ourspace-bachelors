# Social graph event contracts (v1)

Machine-readable fixtures for the integration events published by `services/social-graph` on the durable topic
exchange `ourspace.social-graph`. The narrative contract remains [docs/SOCIAL_GRAPH.md](../../../docs/SOCIAL_GRAPH.md);
these files are the reviewable wire schema and are checked against events emitted by real operations in
`SocialGraphEventContractTests`.

## Files

- `catalog.json` maps each event type to its payload schema and aggregate version.
- `envelope.v1.schema.json` defines the common JSON envelope.
- `<event>.v1.schema.json` defines the exact payload (`additionalProperties: false`).

## Compatibility rules

- JSON is UTF-8, camelCase. UUIDs are lowercase or uppercase GUID strings; timestamps are UTC ISO-8601.
- All v1 events share envelope `schemaVersion: 1` and `producer: "social-graph"`.
- `aggregateId` is the request, friendship or block ID. `aggregateVersion` increases for later lifecycle events of
  the same aggregate (for example request lifecycle `1 -> 2`, friendship `1 -> 2`, block `1 -> 2`).
- Adding an optional payload field is additive within v1 only when every consumer can ignore unknown fields; the
  fixture schemas currently reject unknown fields, so any payload change is a contract change: update the fixture,
  the producer and consumers together and record the compatibility decision. Breaking changes require a new
  `.v2` event type; never reinterpret an existing v1 payload.
- Consumers must deduplicate by `eventId`, ignore events whose `aggregateVersion` is not newer than their stored
  version for the aggregate, and acknowledge only after atomically committing inbox state and their projection.
- Publishing is at-least-once. Outbox replay (`--replay-outbox`) republishes retained events without changing their
  processed state, so consumers must tolerate duplicates and out-of-order delivery across aggregates.

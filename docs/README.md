# OurSpace documentation index

Status: current as of 2026-12-28. Historical implementation notes inside some documents are marked explicitly; use the canonical documents below when behavior or configuration is ambiguous.

## Current feature documentation

- **Profiles:** [BACKEND_FOUNDATION.md](BACKEND_FOUNDATION.md), [PROFILE_DOCUMENT_SPEC.md](PROFILE_DOCUMENT_SPEC.md), [PROFILE_STYLE_CATALOG.md](PROFILE_STYLE_CATALOG.md), [RUNTIME_V1_CONTRACT.md](RUNTIME_V1_CONTRACT.md), [BENCHMARK_RESULTS.md](BENCHMARK_RESULTS.md)
- **Trusted frontend:** [FRONTEND.md](FRONTEND.md), [DESIGN_SYSTEM.md](DESIGN_SYSTEM.md)
- **Authentication and sessions:** [AUTHENTICATION.md](AUTHENTICATION.md)
- **Account lifecycle and service consistency:** [ACCOUNT_LIFECYCLE.md](ACCOUNT_LIFECYCLE.md)
- **Social graph:** [SOCIAL_GRAPH.md](SOCIAL_GRAPH.md), [SOCIAL_PLATFORM_ARCHITECTURE.md](SOCIAL_PLATFORM_ARCHITECTURE.md)
- **Content service:** [CONTENT.md](CONTENT.md) (C1 text posts/audiences and C2 bounded image/audio/video media implemented; C3 moderation staged)
- **API and worker contracts:** [DOMAIN_AND_API_CONTRACTS.md](DOMAIN_AND_API_CONTRACTS.md); machine-readable event fixtures under `contracts/social-graph/events/` and `contracts/content/events/`
- **Source organization:** [PROJECT_STRUCTURE.md](PROJECT_STRUCTURE.md)
- **Configuration and local deployment:** [CONFIGURATION.md](CONFIGURATION.md), [LOCAL_DEPLOYMENT.md](LOCAL_DEPLOYMENT.md)
- **Decisions and roadmap:** [ARCHITECTURE_DECISIONS.md](ARCHITECTURE_DECISIONS.md), [IMPLEMENTATION_ROADMAP.md](IMPLEMENTATION_ROADMAP.md), [MVP_SPECIFICATION.md](MVP_SPECIFICATION.md)

## Canonical vs historical

- For current HTTP routes, worker endpoints and cross-cutting API conventions, use [DOMAIN_AND_API_CONTRACTS.md](DOMAIN_AND_API_CONTRACTS.md) and the feature docs above.
- `ARCHITECTURE_DECISIONS.md` records decisions chronologically. Earlier “decisions still requiring evidence” lists are historical; later ADRs (ADR-014 through ADR-019) resolve many of them.
- `RUNTIME_V1_CONTRACT.md` freezes the v1 runtime baseline; v2 document/artifact behavior is specified in [PROFILE_DOCUMENT_SPEC.md](PROFILE_DOCUMENT_SPEC.md).
- `AUTHENTICATION_IMPLEMENTATION_PLAN.md` is the original implementation plan; current behavior is in [AUTHENTICATION.md](AUTHENTICATION.md) and [FRONTEND.md](FRONTEND.md).
- `LOCAL_DEPLOYMENT.md` contains operational commands and verification history; generated secret files under `.local/deployment` are never committed.

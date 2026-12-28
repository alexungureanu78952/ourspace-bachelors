import type { Diagnostic } from '../../contracts/src/diagnostics.js';
import type {
  ArtifactMetadata,
  ArtifactMetadataV2,
  RuntimeDescriptor,
  RuntimeDescriptorV2,
} from '../../contracts/src/schemas.js';

/** Diagnostic shape accepted by the Profiles worker API (a superset of runtime diagnostics' severities). */
export interface WorkerDiagnostic {
  code: string;
  severity: 'error' | 'warning';
  message: string;
  path: string;
  recommendation?: string;
}

export interface AttemptRequest {
  source: unknown;
  data: unknown;
  runtime: RuntimeDescriptor | RuntimeDescriptorV2;
  framingOrigin: string;
  assetOrigin?: string;
}

export interface SubmittedArtifact {
  html: string;
  headers: Readonly<Record<string, string>>;
  metadata: ArtifactMetadata | ArtifactMetadataV2;
}

export type AttemptResult =
  | { outcome: 'succeeded'; diagnostics: []; artifact: SubmittedArtifact }
  | { outcome: 'rejected'; diagnostics: (Diagnostic | WorkerDiagnostic)[] }
  | { outcome: 'failed'; diagnostics: WorkerDiagnostic[]; transient?: boolean };

/** Response of POST /internal/v1/build-jobs/claim. */
export interface Claim {
  jobId: string;
  attemptId: string;
  attemptNumber: number;
  fencingToken: number;
  leaseExpiresAt: string;
  source: unknown;
  data: unknown;
  assetOrigin: string;
}

export interface Lease {
  leaseExpiresAt: string;
  cancellationRequested: boolean;
}

export interface Completion {
  fencingToken: number;
  outcome: AttemptResult['outcome'];
  transient: boolean;
  diagnostics: (Diagnostic | WorkerDiagnostic)[];
  artifact?: SubmittedArtifact;
}

export interface GenerationContentItem {
  type: 'section' | 'list' | 'facts' | 'links' | 'avatar';
  id: string;
}

/** Response of POST /internal/v1/moderation-reviews/claim. */
export interface ModerationClaim {
  reviewId: string;
  fencingToken: number;
  leaseExpiresAt: string;
  displayName: string;
  tagline: string;
  mood: string;
  bio: string;
  sections: { id: string; heading: string; body: string }[];
  lists: { id: string; title: string; items: string[] }[];
  facts: { id: string; title: string; items: { label: string; value: string }[] }[];
  links: { id: string; label: string; url: string }[];
  avatar: { assetId: string; alt: string } | null;
}

/** Response of POST /internal/v1/avatar-jobs/claim. */
export interface AvatarClaim {
  jobId: string;
  fencingToken: number;
  leaseExpiresAt: string;
  originalBase64: string;
}

export interface AvatarCompletion {
  fencingToken: number;
  succeeded: boolean;
  webpBase64?: string;
  width?: number;
  height?: number;
  sha256?: string;
  reason?: string;
}

/** Response of POST /internal/v1/media-jobs/claim (content media worker). */
export interface MediaClaim {
  jobId: string;
  kind: 'image' | 'audio' | 'video';
  declaredContentType: string;
  fencingToken: number;
  leaseExpiresAt: string;
  originalBase64: string;
}

export interface MediaVariantReport {
  name: string;
  contentType: string;
  base64: string;
  width?: number;
  height?: number;
  durationMs?: number;
}

export interface MediaCompletion {
  fencingToken: number;
  succeeded: boolean;
  variants?: MediaVariantReport[];
  reason?: string;
}

export interface ModerationReport {
  fencingToken: number;
  /** null means the provider failed; Profiles retries, then hands the review to a human. */
  approved: boolean | null;
  provider: string;
  model: string;
  categories: string[];
  reason: string;
}

/** Response of POST /internal/v1/generation-runs/claim. */
export interface GenerationClaim {
  runId: string;
  stepNumber: number;
  kind: 'generate' | 'repair';
  /** The creator's chosen generation mode: document, plan, theme, ranked or repair. */
  mode: 'document' | 'plan' | 'theme' | 'ranked' | 'repair';
  /** Required for theme mode; the template the creator selected. */
  templateId: string | null;
  fencingToken: number;
  leaseExpiresAt: string;
  prompt: string;
  previousSource: { manifest: Record<string, string>; files: Record<string, string> } | null;
  /** Only identifiers and collection types, never the text of a content item. */
  content: GenerationContentItem[];
  feedback: WorkerDiagnostic[];
  remainingTokens: number;
}

export interface GenerationReport {
  fencingToken: number;
  outcome: 'candidate' | 'invalid_output' | 'provider_error';
  transient: boolean;
  provider: string;
  model: string;
  promptVersion: string;
  inputTokens: number;
  outputTokens: number;
  latencyMs: number;
  diagnostics: WorkerDiagnostic[];
  authoring?: 'document' | 'code';
  files?: { 'Profile.tsx'?: string; 'styles.css'?: string; 'profile.json'?: string };
  /** Ranked mode: all valid candidate documents, best first. */
  alternatives?: string[];
}

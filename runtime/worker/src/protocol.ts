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
  type: 'section' | 'list' | 'facts';
  id: string;
}

/** Response of POST /internal/v1/generation-runs/claim. */
export interface GenerationClaim {
  runId: string;
  stepNumber: number;
  kind: 'generate' | 'repair';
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
}

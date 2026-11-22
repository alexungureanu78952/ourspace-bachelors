import type { Diagnostic } from '../../contracts/src/diagnostics.js';
import type { ArtifactMetadata, RuntimeDescriptor } from '../../contracts/src/schemas.js';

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
  runtime: RuntimeDescriptor;
  framingOrigin: string;
}

export interface SubmittedArtifact {
  html: string;
  headers: Readonly<Record<string, string>>;
  metadata: ArtifactMetadata;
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

// One build attempt: validation and artifact assembly through the trusted runtime. Submitted source is parsed,
// never executed (runtime-v1). Runs inside the sandboxed child process started by sandbox.ts.
import { assembleArtifact, assembleArtifactV2 } from '../../artifacts/src/assemble.js';
import { ContractError } from '../../contracts/src/diagnostics.js';
import { VERSIONS } from '../../contracts/src/policy.js';
import type { AttemptRequest, AttemptResult } from './protocol.js';

export function runAttempt(request: AttemptRequest): AttemptResult {
  try {
    const artifact =
      request.runtime.runtimeVersion === VERSIONS.runtimeV2
        ? assembleArtifactV2(
            request.source,
            request.data,
            request.runtime,
            request.framingOrigin,
            request.assetOrigin ?? '',
          )
        : assembleArtifact(request.source, request.data, request.runtime, request.framingOrigin);
    return {
      outcome: 'succeeded',
      diagnostics: [],
      artifact: { html: artifact.html, headers: artifact.headers, metadata: artifact.metadata },
    };
  } catch (error) {
    if (error instanceof ContractError) {
      return { outcome: 'rejected', diagnostics: [...error.diagnostics] };
    }
    return {
      outcome: 'failed',
      diagnostics: [
        {
          code: 'BUILD_INTERNAL',
          severity: 'error',
          message: 'The validator failed unexpectedly.',
          path: '$',
          recommendation: 'Retry later; if it persists, report it.',
        },
      ],
    };
  }
}

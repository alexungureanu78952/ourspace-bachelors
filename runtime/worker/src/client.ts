import type {
  AvatarClaim,
  AvatarCompletion,
  Claim,
  Completion,
  GenerationClaim,
  GenerationReport,
  Lease,
  MediaClaim,
  MediaCompletion,
  ModerationClaim,
  ModerationReport,
} from './protocol.js';

export class StaleLeaseError extends Error {
  constructor() {
    super('The lease is no longer held.');
    this.name = 'StaleLeaseError';
  }
}

export interface TokenSource {
  token(): Promise<string>;
  /** Drops a cached token after the server rejected it. */
  invalidate(): void;
}

export interface ClientCredentials {
  tokenEndpoint: string;
  clientId: string;
  clientSecret: string;
  scope: string;
}

/** OAuth client-credentials token with in-memory caching until shortly before expiry. */
export class ClientCredentialsTokenSource implements TokenSource {
  private cached: { value: string; expiresAt: number } | undefined;

  constructor(
    private readonly credentials: ClientCredentials,
    private readonly fetcher: typeof fetch = fetch,
  ) {}

  async token(): Promise<string> {
    if (this.cached && Date.now() < this.cached.expiresAt) return this.cached.value;
    const response = await this.fetcher(this.credentials.tokenEndpoint, {
      method: 'POST',
      headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
      body: new URLSearchParams({
        grant_type: 'client_credentials',
        client_id: this.credentials.clientId,
        client_secret: this.credentials.clientSecret,
        scope: this.credentials.scope,
      }),
    });
    if (!response.ok) throw new Error('Token request failed with HTTP ' + String(response.status));
    const body = (await response.json()) as { access_token?: unknown; expires_in?: unknown };
    if (typeof body.access_token !== 'string' || typeof body.expires_in !== 'number') {
      throw new Error('Token response is malformed.');
    }
    this.cached = {
      value: body.access_token,
      expiresAt: Date.now() + Math.max(0, body.expires_in - 30) * 1000,
    };
    return body.access_token;
  }

  invalidate(): void {
    this.cached = undefined;
  }
}

/** Client for the Profiles internal worker endpoints (/internal/v1/build-jobs). */
export class ProfilesWorkerClient {
  constructor(
    private readonly origin: string,
    private readonly tokens: TokenSource,
    private readonly fetcher: typeof fetch = fetch,
  ) {}

  async claim(workerId: string): Promise<Claim | undefined> {
    const response = await this.post('/internal/v1/build-jobs/claim', { workerId });
    if (response.status === 204) return undefined;
    await this.ensureOk(response);
    return (await response.json()) as Claim;
  }

  async heartbeat(jobId: string, fencingToken: number): Promise<Lease> {
    const response = await this.post(
      `/internal/v1/build-jobs/${encodeURIComponent(jobId)}/heartbeat`,
      { fencingToken },
    );
    await this.ensureOk(response);
    return (await response.json()) as Lease;
  }

  async complete(jobId: string, completion: Completion): Promise<void> {
    const response = await this.post(
      `/internal/v1/build-jobs/${encodeURIComponent(jobId)}/completion`,
      completion,
    );
    await this.ensureOk(response);
  }

  async claimGeneration(workerId: string): Promise<GenerationClaim | undefined> {
    const response = await this.post('/internal/v1/generation-runs/claim', { workerId });
    if (response.status === 204) return undefined;
    await this.ensureOk(response);
    return (await response.json()) as GenerationClaim;
  }

  async heartbeatGeneration(runId: string, fencingToken: number): Promise<Lease> {
    const response = await this.post(
      `/internal/v1/generation-runs/${encodeURIComponent(runId)}/heartbeat`,
      { fencingToken },
    );
    await this.ensureOk(response);
    return (await response.json()) as Lease;
  }

  async reportGeneration(runId: string, report: GenerationReport): Promise<void> {
    const response = await this.post(
      `/internal/v1/generation-runs/${encodeURIComponent(runId)}/steps`,
      report,
    );
    await this.ensureOk(response);
  }

  async claimAvatar(): Promise<AvatarClaim | undefined> {
    const response = await this.post('/internal/v1/avatar-jobs/claim', {});
    if (response.status === 204) return undefined;
    await this.ensureOk(response);
    return (await response.json()) as AvatarClaim;
  }

  async heartbeatAvatar(jobId: string, fencingToken: number): Promise<Lease> {
    const response = await this.post(
      `/internal/v1/avatar-jobs/${encodeURIComponent(jobId)}/heartbeat`,
      { fencingToken },
    );
    await this.ensureOk(response);
    return (await response.json()) as Lease;
  }

  async completeAvatar(jobId: string, completion: AvatarCompletion): Promise<void> {
    const response = await this.post(
      `/internal/v1/avatar-jobs/${encodeURIComponent(jobId)}/completion`,
      completion,
    );
    await this.ensureOk(response);
  }

  async claimModeration(): Promise<ModerationClaim | undefined> {
    const response = await this.post('/internal/v1/moderation-reviews/claim', {});
    if (response.status === 204) return undefined;
    await this.ensureOk(response);
    return (await response.json()) as ModerationClaim;
  }

  async heartbeatModeration(reviewId: string, fencingToken: number): Promise<Lease> {
    const response = await this.post(
      `/internal/v1/moderation-reviews/${encodeURIComponent(reviewId)}/heartbeat`,
      { fencingToken },
    );
    await this.ensureOk(response);
    return (await response.json()) as Lease;
  }

  async reportModeration(reviewId: string, report: ModerationReport): Promise<void> {
    const response = await this.post(
      `/internal/v1/moderation-reviews/${encodeURIComponent(reviewId)}/completion`,
      report,
    );
    await this.ensureOk(response);
  }

  async claimMedia(): Promise<MediaClaim | undefined> {
    const response = await this.post('/internal/v1/media-jobs/claim', {});
    if (response.status === 204) return undefined;
    await this.ensureOk(response);
    return (await response.json()) as MediaClaim;
  }

  async heartbeatMedia(jobId: string, fencingToken: number): Promise<Lease> {
    const response = await this.post(
      `/internal/v1/media-jobs/${encodeURIComponent(jobId)}/heartbeat`,
      { fencingToken },
    );
    await this.ensureOk(response);
    return (await response.json()) as Lease;
  }

  async completeMedia(jobId: string, completion: MediaCompletion): Promise<void> {
    const response = await this.post(
      `/internal/v1/media-jobs/${encodeURIComponent(jobId)}/completion`,
      completion,
    );
    await this.ensureOk(response);
  }

  private async post(path: string, body: unknown): Promise<Response> {
    for (let attempt = 0; ; attempt++) {
      const response = await this.fetcher(this.origin + path, {
        method: 'POST',
        headers: {
          Authorization: 'Bearer ' + (await this.tokens.token()),
          'Content-Type': 'application/json',
        },
        body: JSON.stringify(body),
      });
      if (response.status !== 401 || attempt > 0) return response;
      // An expired or rotated token: fetch a new one once.
      await response.body?.cancel();
      this.tokens.invalidate();
    }
  }

  private async ensureOk(response: Response): Promise<void> {
    if (response.ok) return;
    const detail = await response.text().catch(() => '');
    if (response.status === 409) throw new StaleLeaseError();
    throw new Error(`Profiles returned HTTP ${String(response.status)}: ${detail.slice(0, 300)}`);
  }
}

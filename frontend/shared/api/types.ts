export type Profile = {
  id: string;
  ownerId: string;
  displayName: string;
  handle: string;
  bio: string;
  createdAt: string;
};

export type ProfileContent = {
  schemaVersion: 'profile-data-v2';
  displayName: string;
  tagline: string;
  mood: string;
  bio: string;
  sections: { id: string; heading: string; body: string }[];
  lists: { id: string; title: string; items: string[] }[];
  facts: { id: string; title: string; items: { label: string; value: string }[] }[];
  links: { id: string; label: string; url: string }[];
  avatar: { assetId: string; alt: string } | null;
};

export type ProfileContentResponse = { version: number; content: ProfileContent };

export type SourceFiles = { 'Profile.tsx': string; 'styles.css': string };

export type Revision = {
  id: string;
  profileId: string;
  parentRevisionId: string | null;
  origin: 'manual' | 'ai' | 'repair';
  sourceDigest: string;
  createdAt: string;
  source: {
    manifest: Record<string, string>;
    files: Record<string, string>;
  };
};

export type RevisionSummary = Omit<Revision, 'source'>;

export type BuildDiagnostic = {
  code: string;
  severity: 'error' | 'warning';
  message: string;
  path: string;
  recommendation: string | null;
};

export type BuildJob = {
  id: string;
  status: 'queued' | 'running' | 'succeeded' | 'failed' | 'rejected' | 'cancelled';
  attemptCount: number;
  artifactId: string | null;
  diagnostics: BuildDiagnostic[];
};

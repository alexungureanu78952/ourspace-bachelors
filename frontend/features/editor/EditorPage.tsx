'use client';

import { useEffect, useState } from 'react';
import { useRouter } from 'next/navigation';
import type { ProfileDocument } from '../../../runtime/document/src/schema.js';
import { getLatestRevision } from '@/shared/api/revisions';
import { getMyProfile, getProfileContent } from '@/shared/api/profiles';
import type { Profile, ProfileContent } from '@/shared/api/types';
import { useAuth, Shell } from '@/features/account';
import { Spinner } from '@/shared/components/Spinner';
import { ErrorBanner } from '@/shared/components/ErrorBanner';
import { Editor } from './Editor';
import { defaultDocument, normalizeDocument } from './model';

export default function EditorPage() {
  const auth = useAuth();
  const router = useRouter();
  const [profile, setProfile] = useState<Profile | null | undefined>(undefined);
  const [content, setContent] = useState<ProfileContent | null>(null);
  const [document, setDocument] = useState<ProfileDocument | null>(null);
  const [revisionId, setRevisionId] = useState<string | null>(null);
  const [fromTemplate, setFromTemplate] = useState(false);
  const [error, setError] = useState('');

  useEffect(() => {
    if (auth.kind !== 'ready') return;
    getMyProfile()
      .then(async (p) => {
        setProfile(p);
        if (!p) {
          router.replace('/create');
          return;
        }
        const [loadedContent, latest] = await Promise.all([
          getProfileContent(p.id),
          getLatestRevision(p.id),
        ]);
        setContent(loadedContent.content);
        const json = latest?.source.files['profile.json'];
        if (latest?.source.manifest.schemaVersion === 'profile-source-v2' && json) {
          try {
            setDocument(normalizeDocument(JSON.parse(json), loadedContent.content));
            setRevisionId(latest.id);
            setFromTemplate(false);
            return;
          } catch {
            // Fall through to a template.
          }
        }
        setDocument(defaultDocument(loadedContent.content));
        setFromTemplate(true);
      })
      .catch((caught) => {
        setProfile(null);
        setError(caught instanceof Error ? caught.message : 'Could not load the editor.');
      });
  }, [auth.kind, router]);

  if (auth.kind === 'loading') return <Spinner />;
  if (auth.kind !== 'ready') return null;
  if (profile === undefined || (profile && (!content || !document))) return <Spinner />;
  if (profile === null || !content || !document)
    return <ErrorBanner message={error || 'Could not load the editor.'} />;

  return (
    <Shell user={auth.user} wide>
      <Editor
        profile={profile}
        content={content}
        initialDocument={document}
        initialRevisionId={revisionId}
        fromTemplate={fromTemplate}
      />
    </Shell>
  );
}

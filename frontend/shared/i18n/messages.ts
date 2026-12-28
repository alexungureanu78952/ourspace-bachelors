import { accountMessages } from '@/features/account/messages';
import { contentMessages } from '@/features/content/messages';
import { designMessages } from '@/features/design/messages';
import { editorMessages } from '@/features/editor/messages';
import { friendsMessages } from '@/features/friends/messages';
import { homeMessages } from '@/features/home/messages';
import { onboardingMessages } from '@/features/onboarding/messages';
import { profileMessages } from '@/features/profile/messages';
import { postsMessages } from '@/features/posts/messages';
import { generationMessages } from '@/shared/generation/messages';

export type Locale = 'en' | 'ro';

const en = {
  landing: homeMessages.en.landing,
  profile: profileMessages.en.profile,
  create: onboardingMessages.en.create,
  edit: contentMessages.en.edit,
  shell: accountMessages.en.shell,
  friends: friendsMessages.en.friends,
  posts: postsMessages.en.posts,
  editor: editorMessages.en.editor,
  generation: generationMessages.en.generation,
  design: designMessages.en.design,
};

export type Translations = typeof en;

const ro: Translations = {
  landing: homeMessages.ro.landing,
  profile: profileMessages.ro.profile,
  create: onboardingMessages.ro.create,
  edit: contentMessages.ro.edit,
  shell: accountMessages.ro.shell,
  friends: friendsMessages.ro.friends,
  posts: postsMessages.ro.posts,
  editor: editorMessages.ro.editor,
  generation: generationMessages.ro.generation,
  design: designMessages.ro.design,
};

export const translations: Record<Locale, Translations> = { en, ro };

'use client';

import { createContext, useContext, useState, useEffect, type ReactNode } from 'react';

export type Locale = 'en' | 'ro';

export type Translations = {
  landing: {
    eyebrow: string;
    headlineL1: string;
    headlineL2: string;
    description: string;
    signIn: string;
    newHere: string;
  };
  profile: {
    title: string;
    created: string;
    edit: string;
    displayName: string;
    bio: string;
    previewTitle: string;
  };
  create: {
    title: string;
    subtitle: string;
    displayName: string;
    bio: string;
    bioOptional: string;
    displayNamePlaceholder: string;
    bioPlaceholder: string;
    submit: string;
    submitting: string;
    displayNameRequired: string;
    fallbackError: string;
  };
  edit: {
    title: string;
    subtitle: string;
    displayName: string;
    tagline: string;
    mood: string;
    bio: string;
    sections: string;
    addSection: string;
    sectionHeading: string;
    sectionBody: string;
    lists: string;
    addList: string;
    listTitle: string;
    listItems: string;
    listItemsHint: string;
    facts: string;
    addFact: string;
    factTitle: string;
    factLabel: string;
    factValue: string;
    addFactItem: string;
    remove: string;
    submit: string;
    submitting: string;
    cancel: string;
    displayNameRequired: string;
    versionConflict: string;
    saved: string;
    optional: string;
    fallbackError: string;
  };
  shell: {
    signOut: string;
  };
  design: {
    open: string;
    title: string;
    subtitle: string;
    source: string;
    styles: string;
    build: string;
    saving: string;
    queued: string;
    running: string;
    succeeded: string;
    rejected: string;
    failed: string;
    cancelled: string;
    preview: string;
    previewEmpty: string;
    diagnostics: string;
    back: string;
    fallbackError: string;
    ai: {
      title: string;
      hint: string;
      placeholder: string;
      fromCurrent: string;
      generate: string;
      cancel: string;
      attempt: string;
      queued: string;
      generating: string;
      building: string;
      succeeded: string;
      failed: string;
      exhausted: string;
      cancelled: string;
    };
  };
};

const translations: Record<Locale, Translations> = {
  en: {
    landing: {
      eyebrow: '✦ OurSpace',
      headlineL1: 'Your space.',
      headlineL2: 'Your story.',
      description: 'A place to share who you are. Create your profile once, own it forever.',
      signIn: 'Sign in',
      newHere: 'New here? Create an account from the sign-in page.',
    },
    profile: {
      title: 'Your profile',
      created: 'Created',
      edit: 'Edit',
      displayName: 'Display name',
      bio: 'Bio',
      previewTitle: 'Profile preview',
    },
    create: {
      title: 'Create your profile',
      subtitle: 'You get one profile per account — make it yours.',
      displayName: 'Display name',
      bio: 'Bio',
      bioOptional: '— optional',
      displayNamePlaceholder: 'How should we call you?',
      bioPlaceholder: 'Tell people a bit about yourself…',
      submit: 'Create profile',
      submitting: 'Creating…',
      displayNameRequired: 'Display name is required.',
      fallbackError: 'Something went wrong.',
    },
    edit: {
      title: 'Edit your profile',
      subtitle:
        'This is the personal content your layout shows. It is never sent to the AI provider.',
      displayName: 'Display name',
      tagline: 'Tagline',
      mood: 'Mood',
      bio: 'Bio',
      sections: 'Sections',
      addSection: 'Add section',
      sectionHeading: 'Heading',
      sectionBody: 'Text',
      lists: 'Lists',
      addList: 'Add list',
      listTitle: 'Title',
      listItems: 'Items, one per line',
      listItemsHint: 'One item per line.',
      facts: 'Facts',
      addFact: 'Add facts group',
      factTitle: 'Title',
      factLabel: 'Label',
      factValue: 'Value',
      addFactItem: 'Add fact',
      remove: 'Remove',
      submit: 'Save changes',
      submitting: 'Saving…',
      cancel: 'Cancel',
      displayNameRequired: 'Display name is required.',
      versionConflict: 'This content changed elsewhere. Reload before saving again.',
      saved: 'Saved. New builds use the updated content.',
      optional: '— optional',
      fallbackError: 'Something went wrong.',
    },
    shell: {
      signOut: 'Sign out',
    },
    design: {
      open: 'Design layout',
      title: 'Design your layout',
      subtitle:
        'Edit the layout (a limited JSX subset) and its CSS. Every save creates a new revision that is validated before you can preview it.',
      source: 'Layout — Profile.tsx',
      styles: 'Styles — styles.css',
      build: 'Save and validate',
      saving: 'Saving…',
      queued: 'Waiting for the validator…',
      running: 'Validating…',
      succeeded: 'Valid. Preview updated.',
      rejected: 'This layout uses something that is not supported yet:',
      failed: 'Validation could not finish:',
      cancelled: 'Validation was cancelled.',
      preview: 'Sandboxed preview',
      previewEmpty: 'Save and validate to see a preview.',
      diagnostics: 'Problems',
      back: 'Back to profile',
      fallbackError: 'Something went wrong.',
      ai: {
        title: 'Generate with AI',
        hint: 'Describe the look and feel you want. Your name, bio and sections are never sent to the AI provider; your description is (and your current layout code, if you start from it), so leave personal details out. The result is validated like any manual edit and can be changed afterwards.',
        placeholder: 'e.g. A calm, green, nature-inspired page with large serif headings',
        fromCurrent: 'Start from my current layout',
        generate: 'Generate',
        cancel: 'Stop',
        attempt: 'Attempt',
        queued: 'Waiting for the generator…',
        generating: 'Designing your page…',
        building: 'Validating the design…',
        succeeded: 'Done. The new layout is in the editor and the preview.',
        failed: 'Generation failed:',
        exhausted:
          'The AI could not produce a valid layout within its attempts. Its last try is in the editor; these problems remain:',
        cancelled: 'Generation stopped.',
      },
    },
  },
  ro: {
    landing: {
      eyebrow: '✦ OurSpace',
      headlineL1: 'Spațiul tău.',
      headlineL2: 'Povestea ta.',
      description:
        'Un loc unde să te prezinți. Creează-ți profilul o dată, păstrează-l pentru totdeauna.',
      signIn: 'Autentificare',
      newHere: 'Ești nou? Creează un cont din pagina de autentificare.',
    },
    profile: {
      title: 'Profilul tău',
      created: 'Creat',
      edit: 'Editează',
      displayName: 'Nume afișat',
      bio: 'Bio',
      previewTitle: 'Previzualizare profil',
    },
    create: {
      title: 'Creează-ți profilul',
      subtitle: 'Un singur profil per cont — fă-l al tău.',
      displayName: 'Nume afișat',
      bio: 'Bio',
      bioOptional: '— opțional',
      displayNamePlaceholder: 'Cum să te strigăm?',
      bioPlaceholder: 'Spune-le oamenilor câte ceva despre tine…',
      submit: 'Creează profilul',
      submitting: 'Se creează…',
      displayNameRequired: 'Numele afișat este obligatoriu.',
      fallbackError: 'Ceva nu a mers bine.',
    },
    edit: {
      title: 'Editează-ți profilul',
      subtitle:
        'Acesta este conținutul personal pe care îl afișează aspectul tău. Nu este trimis niciodată furnizorului AI.',
      displayName: 'Nume afișat',
      tagline: 'Slogan',
      mood: 'Stare',
      bio: 'Bio',
      sections: 'Secțiuni',
      addSection: 'Adaugă secțiune',
      sectionHeading: 'Titlu',
      sectionBody: 'Text',
      lists: 'Liste',
      addList: 'Adaugă listă',
      listTitle: 'Titlu',
      listItems: 'Elemente, câte unul pe linie',
      listItemsHint: 'Câte un element pe linie.',
      facts: 'Fapte',
      addFact: 'Adaugă grup de fapte',
      factTitle: 'Titlu',
      factLabel: 'Etichetă',
      factValue: 'Valoare',
      addFactItem: 'Adaugă fapt',
      remove: 'Elimină',
      submit: 'Salvează modificările',
      submitting: 'Se salvează…',
      cancel: 'Anulează',
      displayNameRequired: 'Numele afișat este obligatoriu.',
      versionConflict:
        'Conținutul a fost modificat în altă parte. Reîncarcă înainte de a salva din nou.',
      saved: 'Salvat. Compilările noi folosesc conținutul actualizat.',
      optional: '— opțional',
      fallbackError: 'Ceva nu a mers bine.',
    },
    shell: {
      signOut: 'Deconectare',
    },
    design: {
      open: 'Design aspect',
      title: 'Designul profilului',
      subtitle:
        'Editează aspectul (un subset limitat de JSX) și CSS-ul. Fiecare salvare creează o revizie nouă, validată înainte de previzualizare.',
      source: 'Aspect — Profile.tsx',
      styles: 'Stiluri — styles.css',
      build: 'Salvează și validează',
      saving: 'Se salvează…',
      queued: 'Se așteaptă validatorul…',
      running: 'Se validează…',
      succeeded: 'Valid. Previzualizarea a fost actualizată.',
      rejected: 'Aspectul folosește ceva ce nu este încă suportat:',
      failed: 'Validarea nu s-a putut finaliza:',
      cancelled: 'Validarea a fost anulată.',
      preview: 'Previzualizare izolată',
      previewEmpty: 'Salvează și validează pentru a vedea o previzualizare.',
      diagnostics: 'Probleme',
      back: 'Înapoi la profil',
      fallbackError: 'Ceva nu a mers bine.',
      ai: {
        title: 'Generează cu AI',
        hint: 'Descrie aspectul dorit. Numele, bio-ul și secțiunile tale nu sunt trimise niciodată furnizorului AI; descrierea este trimisă (și codul aspectului actual, dacă pornești de la el), așa că nu include detalii personale. Rezultatul este validat ca orice editare manuală și poate fi modificat ulterior.',
        placeholder: 'ex. O pagină calmă, verde, inspirată din natură, cu titluri mari serif',
        fromCurrent: 'Pornește de la aspectul meu actual',
        generate: 'Generează',
        cancel: 'Oprește',
        attempt: 'Încercarea',
        queued: 'Se așteaptă generatorul…',
        generating: 'Se creează pagina…',
        building: 'Se validează designul…',
        succeeded: 'Gata. Noul aspect este în editor și în previzualizare.',
        failed: 'Generarea a eșuat:',
        exhausted:
          'AI-ul nu a reușit să creeze un aspect valid în limita încercărilor. Ultima încercare este în editor; au rămas aceste probleme:',
        cancelled: 'Generarea a fost oprită.',
      },
    },
  },
};

interface I18nContextValue {
  locale: Locale;
  setLocale: (locale: Locale) => void;
  t: Translations;
}

const I18nContext = createContext<I18nContextValue | null>(null);

export function I18nProvider({ children }: { children: ReactNode }) {
  // Start with 'en' to match the static-export server render, then hydrate from localStorage.
  const [locale, setLocaleState] = useState<Locale>('en');

  useEffect(() => {
    try {
      const saved = localStorage.getItem('locale') as Locale | null;
      if (saved === 'ro') setLocaleState('ro');
    } catch {
      // localStorage unavailable (private browsing, etc.)
    }
  }, []);

  function setLocale(next: Locale) {
    setLocaleState(next);
    try {
      localStorage.setItem('locale', next);
    } catch {
      // ignore
    }
    // Plain cookie so the BFF can read it on /bff/login and forward locale
    // to the Identity service via the ui_locales OIDC parameter.
    try {
      document.cookie = `locale=${next}; Path=/; SameSite=Lax; Secure`;
    } catch {
      // ignore
    }
  }

  return (
    <I18nContext.Provider value={{ locale, setLocale, t: translations[locale] }}>
      {children}
    </I18nContext.Provider>
  );
}

export function useTranslation() {
  const ctx = useContext(I18nContext);
  if (!ctx) throw new Error('useTranslation must be used inside I18nProvider');
  return ctx;
}

// Date locale map — extend when adding more locales.
export const dateLocaleMap: Record<Locale, string> = {
  en: 'en-US',
  ro: 'ro-RO',
};

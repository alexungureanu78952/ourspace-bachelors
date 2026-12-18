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
    yourPage: string;
    lastBuilt: string;
    previewing: string;
    backToCurrent: string;
    previewLoading: string;
    viewFull: string;
    privatePreview: string;
    refresh: string;
    draftNewer: string;
    noContent: string;
    publication: string;
    notPublished: string;
    published: string;
    reviewPublish: string;
    validationErrors: string;
    validationWarnings: string;
    moderationConsent: string;
    warningsConsent: string;
    publishNow: string;
    publishing: string;
    publishedNotice: string;
    close: string;
    cancel: string;
    retry: string;
    staleContent: string;
    pendingAi: string;
    pendingHuman: string;
    moderationRejected: string;
    moderationReason: string;
    moderationNote: string;
    appeal: string;
    appealHint: string;
    appealPlaceholder: string;
    appealing: string;
    appealSent: string;
    history: string;
    historyEmpty: string;
    currentVersion: string;
    restore: string;
    restoreHint: string;
    restorePrompt: string;
    restoring: string;
    restoredNotice: string;
    cold: string;
    coldHint: string;
    unpublish: string;
    unpublishing: string;
    unpublishConfirm: string;
    publicAddress: string;
    saveHandle: string;
    handleSaved: string;
    handleAliasHint: string;
    emptyTitle: string;
    emptyBody: string;
    openEditor: string;
    editContent: string;
    aiTitle: string;
    aiHint: string;
    aiPlaceholder: string;
    aiDone: string;
    rebuild: string;
    rebuilt: string;
    noRevision: string;
    loadError: string;
  };
  create: {
    title: string;
    subtitle: string;
    displayName: string;
    handle: string;
    handleHint: string;
    handlePlaceholder: string;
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
    factsHint: string;
    addFact: string;
    factTitle: string;
    factLabel: string;
    factValue: string;
    addFactItem: string;
    links: string;
    linksHint: string;
    addLink: string;
    linkLabel: string;
    linkUrl: string;
    avatar: string;
    avatarHint: string;
    uploadAvatar: string;
    avatarAlt: string;
    removeAvatar: string;
    avatarProcessing: string;
    avatarFailed: string;
    avatarSaveHint: string;
    remove: string;
    submit: string;
    submitting: string;
    updatingPage: string;
    cancel: string;
    displayNameRequired: string;
    versionConflict: string;
    saved: string;
    optional: string;
    fallbackError: string;
  };
  shell: {
    signOut: string;
    profile: string;
    content: string;
    editor: string;
    code: string;
    moderation: string;
    theme: string;
    skipToContent: string;
    menu: string;
    closeMenu: string;
    navigation: string;
    appearance: string;
    language: string;
    deleteAccount: string;
    friends: string;
    pendingFriendRequests: string;
  };
  friends: {
    title: string;
    subtitle: string;
    findPeople: string;
    searchLabel: string;
    searchPlaceholder: string;
    searchHint: string;
    searching: string;
    noResults: string;
    searchFailed: string;
    retry: string;
    addFriend: string;
    sending: string;
    requested: string;
    friendsBadge: string;
    incomingRequest: string;
    blockedBadge: string;
    incoming: string;
    outgoing: string;
    friendsList: string;
    blocks: string;
    empty: string;
    accept: string;
    decline: string;
    cancel: string;
    confirm: string;
    remove: string;
    block: string;
    unblock: string;
    confirmRemove: string;
    confirmBlock: string;
    blockHint: string;
    requestSent: string;
    accepted: string;
    declined: string;
    cancelled: string;
    removed: string;
    blocked: string;
    unblocked: string;
    unknownPerson: string;
    actionFailed: string;
    interactionBlocked: string;
    targetUnavailable: string;
    requestChanged: string;
    since: string;
    loadError: string;
  };
  editor: {
    open: string;
    title: string;
    subtitle: string;
    main: string;
    aside: string;
    addComponent: string;
    empty: string;
    dragHint: string;
    layout: string;
    surface: string;
    align: string;
    width: string;
    heading: string;
    variant: string;
    presentation: string;
    columns: string;
    divider: string;
    showTagline: string;
    showMood: string;
    avatar: string;
    contentItem: string;
    moveUp: string;
    moveDown: string;
    toAside: string;
    toMain: string;
    remove: string;
    theme: string;
    palette: string;
    backgroundKind: string;
    backgroundKinds: { solid: string; linear: string; radial: string; pattern: string };
    pattern: string;
    patternInk: string;
    patternScale: string;
    patterns: {
      checker: string;
      stars: string;
      pinstripe: string;
      grid: string;
      dots: string;
      gingham: string;
      diagonal: string;
    };
    patternScales: { small: string; medium: string; large: string };
    angle: string;
    stops: string;
    headingFont: string;
    bodyFont: string;
    scale: string;
    headingWeight: string;
    headingCase: string;
    letterSpacing: string;
    spacing: string;
    shadow: string;
    hover: string;
    radius: string;
    borderWidth: string;
    borderStyle: string;
    contrast: string;
    preview: string;
    previewEmpty: string;
    save: string;
    saving: string;
    saved: string;
    diagnostics: string;
    fromTemplate: string;
    fromCurrent: string;
    back: string;
    viewProfile: string;
    presets: string;
    liveHint: string;
    selectComponent: string;
    editComponent: string;
    layoutHint: string;
    socialWidgets: string;
    socialWidgetsHint: string;
    socialSlotNames: { 'top-friends': string; 'recent-posts': string; guestbook: string };
    fallbackError: string;
    stylePreviewNote: string;
    openBuiltPage: string;
    designCode: string;
    tabsLabel: string;
    tabs: { styles: string; layout: string; component: string; theme: string; ai: string };
    componentTypes: {
      header: string;
      about: string;
      section: string;
      sections: string;
      list: string;
      facts: string;
      links: string;
      divider: string;
    };
    layouts: {
      single: string;
      'two-column': string;
      'sidebar-left': string;
      'sidebar-right': string;
    };
    surfaces: { plain: string; card: string; outlined: string; accent: string };
    aligns: { start: string; center: string; end: string };
    widths: { narrow: string; normal: string; wide: string };
    variants: { plain: string; quote: string; highlight: string };
    listPresentations: { bullets: string; numbered: string; chips: string };
    factsPresentations: { rows: string; grid: string };
    linksPresentations: { buttons: string; list: string };
    avatars: { none: string; circle: string; rounded: string; square: string };
    dividers: { line: string; space: string; dots: string };
    paletteLabels: {
      background: string;
      surface: string;
      text: string;
      mutedText: string;
      accent: string;
      accentText: string;
      border: string;
    };
    scales: { compact: string; normal: string; large: string };
    headingCases: { normal: string; uppercase: string };
    letterSpacings: { tight: string; normal: string; wide: string };
    spacings: { compact: string; normal: string; relaxed: string };
    shadows: { none: string; soft: string; strong: string };
    hovers: { none: string; lift: string; accent: string };
    borderStyles: { solid: string; dashed: string; dotted: string; double: string };
    columnOptions: { '1': string; auto: string };
    buildStatuses: {
      queued: string;
      running: string;
      succeeded: string;
      failed: string;
      rejected: string;
      cancelled: string;
    };
  };
  generation: {
    modes: {
      document: string;
      plan: string;
      theme: string;
      ranked: string;
      repair: string;
    };
    modeLabel: string;
    baseStyle: string;
    compareTitle: string;
    compareHint: string;
    bestMatch: string;
    idea: string;
    useIdea: string;
    ideaApplied: string;
    hints: {
      document: string;
      plan: string;
      theme: string;
      ranked: string;
      repair: string;
    };
    templates: string;
    templateHint: string;
    preview: string;
    templateSearch: string;
    templateSearchPlaceholder: string;
    templateFilter: string;
    templateResults: string;
    noMatchingTemplates: string;
    filters: {
      trending: string;
      all: string;
      core: string;
      retro: string;
      modern: string;
      seasonal: string;
    };
    templateApplied: string;
    repairUnavailable: string;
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
    readonly: string;
    revision: string;
    authoring: string;
    manifest: string;
    copy: string;
    copied: string;
    empty: string;
    openEditor: string;
    documentSource: string;
    saveAndBuild: string;
    documentHint: string;
    validDocument: string;
    invalidJson: string;
    invalidDocument: string;
    privateNote: string;
    privateDetails: string;
    reset: string;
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
      yourPage: 'Your page',
      lastBuilt: 'Last built',
      previewing: 'Previewing',
      backToCurrent: 'Back to current page',
      previewLoading: 'Opening preview…',
      viewFull: 'Open full page',
      privatePreview: 'Private preview — only you can see this until publishing is available.',
      refresh: 'Refresh',
      draftNewer:
        'A newer draft has not built successfully yet. The page below is the last successful build.',
      noContent: 'No sections, lists or facts yet. Add them so your page has something to show.',
      publication: 'Publication',
      notPublished: 'Not published yet.',
      published: 'Published',
      reviewPublish: 'Review and publish',
      validationErrors: 'Fix before publishing',
      validationWarnings: 'Review before publishing',
      moderationConsent:
        'I agree that this page may be reviewed by AI-assisted and human moderators under the Terms of Service.',
      warningsConsent: 'I understand these warnings and want to publish anyway.',
      publishNow: 'Publish page',
      publishing: 'Publishing…',
      publishedNotice: 'Page submitted for moderation. The public link appears after approval.',
      close: 'Close',
      cancel: 'Cancel',
      retry: 'Try again',
      staleContent:
        'Your content changed after this page was built. Rebuild the page, then publish again.',
      pendingAi: 'Under AI review…',
      pendingHuman: 'A human moderator is reviewing your appeal…',
      moderationRejected: 'Rejected by AI moderation.',
      moderationReason: 'Reason',
      moderationNote:
        'An AI moderator reviews this page first. It becomes public when approved; if it is rejected, you can appeal to a human moderator.',
      appeal: 'Appeal this decision',
      appealHint:
        'Explain why the decision is wrong. The page and your explanation go to a human moderator.',
      appealPlaceholder: 'Why should this page be published?',
      appealing: 'Sending appeal…',
      appealSent: 'Appeal sent. A human moderator will review it.',
      history: 'Publish history',
      historyEmpty: 'No publication changes yet.',
      currentVersion: 'Current',
      restore: 'Restore',
      restoreHint:
        'Restoring republishes a previously approved version directly; older copies are re-rendered from their saved recipe.',
      restorePrompt: 'Restore this version as the public page?',
      restoring: 'Restoring…',
      restoredNotice: 'Version restored as the public page.',
      cold: 'Re-renders on restore',
      coldHint:
        'Only the saved recipe is kept; the page is re-rendered when you preview or restore it.',
      unpublish: 'Unpublish',
      unpublishing: 'Unpublishing…',
      unpublishConfirm: 'Take the public page offline?',
      publicAddress: 'Username',
      saveHandle: 'Save username',
      handleSaved: 'Username updated.',
      handleAliasHint:
        'Your previous username keeps redirecting here until someone else claims it.',
      emptyTitle: 'Your page is not built yet',
      emptyBody:
        'Design it visually or describe it to AI. Every save is validated and compiled into the page shown here.',
      openEditor: 'Edit design',
      editContent: 'Edit content',
      aiTitle: 'Design with AI',
      aiHint:
        'Describe the look you want. Your name, bio and content are never sent; only the description and the layout.',
      aiPlaceholder: 'A calm, green, nature-inspired page with large serif headings',
      aiDone: 'Your new page is ready.',
      rebuild: 'Rebuild with current content',
      rebuilt: 'Page rebuilt.',
      noRevision: 'There is no layout to build yet. Open the visual editor first.',
      loadError: 'Could not load your page.',
    },
    create: {
      title: 'Create your profile',
      subtitle: 'You get one profile per account — make it yours.',
      displayName: 'Display name',
      handle: 'Username',
      handleHint: 'Your page will live at /p/username. 3–30 lowercase letters, digits or hyphens.',
      handlePlaceholder: 'e.g. alex-pop',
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
      links: 'Links',
      linksHint:
        'Only public https links. The page shows the destination host next to every label and opens links in a new tab.',
      addLink: 'Add link',
      linkLabel: 'Label',
      linkUrl: 'https URL',
      avatar: 'Profile picture',
      avatarHint:
        'JPEG, PNG or WebP up to 5 MB. The server strips metadata and re-encodes it as a square WebP.',
      uploadAvatar: 'Upload picture',
      avatarAlt: 'Alt text',
      removeAvatar: 'Remove picture',
      avatarProcessing: 'Processing the picture…',
      avatarFailed: 'The picture could not be processed.',
      avatarSaveHint: 'Choose the picture shape on the header component in the visual editor.',
      facts: 'Facts',
      factsHint:
        'A short list of label and value pairs, such as Location → Bucharest or Languages → Romanian, English.',
      addFact: 'Add facts group',
      factTitle: 'Title',
      factLabel: 'Label',
      factValue: 'Value',
      addFactItem: 'Add fact',
      remove: 'Remove',
      submit: 'Save and update page',
      submitting: 'Saving…',
      updatingPage: 'Saved. Updating your page…',
      cancel: 'Cancel',
      displayNameRequired: 'Display name is required.',
      versionConflict: 'This content changed elsewhere. Reload before saving again.',
      saved: 'Saved. New builds use the updated content.',
      optional: '— optional',
      fallbackError: 'Something went wrong.',
    },
    shell: {
      signOut: 'Sign out',
      profile: 'Profile',
      content: 'Content',
      editor: 'Visual editor',
      code: 'Code',
      moderation: 'Moderation',
      theme: 'Toggle light and dark theme',
      skipToContent: 'Skip to content',
      menu: 'Open menu',
      closeMenu: 'Close menu',
      navigation: 'Account menu',
      appearance: 'Appearance',
      language: 'Language',
      deleteAccount: 'Delete account',
      friends: 'Friends',
      pendingFriendRequests: 'Pending friend requests',
    },
    friends: {
      title: 'Friends',
      subtitle:
        'Find people by name or username and manage requests, friendships and blocked accounts.',
      findPeople: 'Find people',
      searchLabel: 'Search by name or username',
      searchPlaceholder: 'e.g. Maria or @maria',
      searchHint: 'Type at least 2 characters to search.',
      searching: 'Searching…',
      noResults: 'No people found.',
      searchFailed: 'Search failed. Try again.',
      retry: 'Try again',
      addFriend: 'Add friend',
      sending: 'Sending…',
      requested: 'Requested',
      friendsBadge: 'Friends',
      incomingRequest: 'Incoming request',
      blockedBadge: 'Blocked',
      incoming: 'Incoming requests',
      outgoing: 'Outgoing requests',
      friendsList: 'Your friends',
      blocks: 'Blocked accounts',
      empty: 'Nothing here yet.',
      accept: 'Accept',
      decline: 'Decline',
      cancel: 'Cancel',
      confirm: 'Confirm',
      remove: 'Remove',
      block: 'Block',
      unblock: 'Unblock',
      confirmRemove: 'Remove this friend?',
      confirmBlock: 'Block this account? Any friendship and pending requests will be removed.',
      blockHint: 'Blocking also removes an existing friendship and cancels pending requests.',
      requestSent: 'Friend request sent.',
      accepted: 'Friend request accepted.',
      declined: 'Friend request declined.',
      cancelled: 'Friend request cancelled.',
      removed: 'Friendship removed.',
      blocked: 'Account blocked.',
      unblocked: 'Account unblocked.',
      unknownPerson: 'Unavailable user',
      actionFailed: 'Something went wrong. Try again.',
      interactionBlocked: 'You cannot interact with this account.',
      targetUnavailable: 'This account is no longer available.',
      requestChanged: 'This request can no longer be completed. Refresh and try again.',
      since: 'Since',
      loadError: 'Could not load your social graph.',
    },
    editor: {
      open: 'Visual editor',
      title: 'Design your page',
      subtitle:
        'Pick a starting style or describe the look you want, then fine-tune the details. The preview updates as you edit.',
      main: 'Main column',
      aside: 'Aside',
      addComponent: 'Add',
      empty: 'No components yet.',
      dragHint: 'Drag a card or use the arrows to reorder.',
      layout: 'Layout',
      surface: 'Surface',
      align: 'Alignment',
      width: 'Width',
      heading: 'Heading',
      variant: 'Variant',
      presentation: 'Presentation',
      columns: 'Columns',
      divider: 'Divider',
      showTagline: 'Show tagline',
      showMood: 'Show mood',
      avatar: 'Profile picture shape',
      contentItem: 'Content',
      moveUp: 'Up',
      moveDown: 'Down',
      toAside: 'To aside',
      toMain: 'To main',
      remove: 'Remove',
      theme: 'Theme',
      palette: 'Colours',
      backgroundKind: 'Background',
      backgroundKinds: {
        solid: 'Solid',
        linear: 'Gradient',
        radial: 'Glow',
        pattern: 'Pattern',
      },
      pattern: 'Pattern',
      patternInk: 'Pattern colour',
      patternScale: 'Pattern size',
      patterns: {
        checker: 'Checkerboard',
        stars: 'Stars',
        pinstripe: 'Pinstripes',
        grid: 'Grid',
        dots: 'Polka dots',
        gingham: 'Gingham',
        diagonal: 'Diagonal stripes',
      },
      patternScales: { small: 'Small', medium: 'Medium', large: 'Large' },
      angle: 'Angle',
      stops: 'Stops',
      headingFont: 'Heading font',
      bodyFont: 'Body font',
      scale: 'Text size',
      headingWeight: 'Heading weight',
      headingCase: 'Heading case',
      letterSpacing: 'Letter spacing',
      spacing: 'Spacing',
      shadow: 'Shadow',
      hover: 'Hover effect',
      radius: 'Corner rounding',
      borderWidth: 'Border width',
      borderStyle: 'Border style',
      contrast: 'Contrast warnings',
      preview: 'Live preview',
      previewEmpty: 'Add a header to see the profile.',
      save: 'Save and build',
      saving: 'Saving…',
      saved: 'Saved. Your page is up to date.',
      diagnostics: 'Build problems',
      fromTemplate: 'Started from a template; your current revision is code.',
      fromCurrent: 'Started from your current layout.',
      back: 'Back to profile',
      viewProfile: 'View my page',
      presets: 'Quick styles',
      liveHint: 'Every change appears in the preview immediately.',
      selectComponent: 'Select a component in Layout to edit it.',
      editComponent: 'Edit component',
      layoutHint:
        'Drag cards or use the arrows. Select a card to edit its properties; the preview follows every change.',
      socialWidgets: 'Social widgets',
      socialWidgetsHint:
        'Top friends, recent posts and the guestbook will appear here once the social services are connected. The page ignores these slots for now.',
      socialSlotNames: {
        'top-friends': 'Top friends',
        'recent-posts': 'Recent posts',
        guestbook: 'Guestbook',
      },
      fallbackError: 'Something went wrong.',
      stylePreviewNote:
        'Pick a style to apply it immediately. Fine-tune in Theme, then save and build.',
      openBuiltPage: 'Open built page',
      designCode: 'Design code',
      tabsLabel: 'Editor sections',
      tabs: {
        styles: 'Styles',
        layout: 'Layout',
        component: 'Selected block',
        theme: 'Theme',
        ai: 'AI design',
      },
      componentTypes: {
        header: 'Header',
        about: 'About',
        section: 'Section',
        sections: 'All sections',
        list: 'List',
        facts: 'Facts',
        links: 'Links',
        divider: 'Divider',
      },
      layouts: {
        single: 'Single column',
        'two-column': 'Two columns',
        'sidebar-left': 'Sidebar on the left',
        'sidebar-right': 'Sidebar on the right',
      },
      surfaces: { plain: 'Plain', card: 'Card', outlined: 'Outlined', accent: 'Accent' },
      aligns: { start: 'Start', center: 'Center', end: 'End' },
      widths: { narrow: 'Narrow', normal: 'Normal', wide: 'Wide' },
      variants: { plain: 'Plain', quote: 'Quote', highlight: 'Highlight' },
      listPresentations: { bullets: 'Bullets', numbered: 'Numbered', chips: 'Chips' },
      factsPresentations: { rows: 'Rows', grid: 'Grid' },
      linksPresentations: { buttons: 'Buttons', list: 'List' },
      avatars: { none: 'None', circle: 'Circle', rounded: 'Rounded', square: 'Square' },
      dividers: { line: 'Line', space: 'Space', dots: 'Dots' },
      paletteLabels: {
        background: 'Page background',
        surface: 'Card surface',
        text: 'Primary text',
        mutedText: 'Secondary text',
        accent: 'Accent',
        accentText: 'Text on accent',
        border: 'Border',
      },
      scales: { compact: 'Compact', normal: 'Normal', large: 'Large' },
      headingCases: { normal: 'Normal case', uppercase: 'Uppercase' },
      letterSpacings: { tight: 'Tight', normal: 'Normal', wide: 'Wide' },
      spacings: { compact: 'Compact', normal: 'Normal', relaxed: 'Relaxed' },
      shadows: { none: 'None', soft: 'Soft', strong: 'Strong' },
      hovers: { none: 'None', lift: 'Lift', accent: 'Accent border' },
      borderStyles: { solid: 'Solid', dashed: 'Dashed', dotted: 'Dotted', double: 'Double' },
      columnOptions: { '1': 'One column', auto: 'Responsive columns' },
      buildStatuses: {
        queued: 'Waiting to build…',
        running: 'Building your page…',
        succeeded: 'Saved and built.',
        failed: 'Build failed.',
        rejected: 'The build found problems.',
        cancelled: 'Build cancelled.',
      },
    },
    generation: {
      modes: {
        document: 'A custom layout',
        plan: 'A full page design',
        theme: 'Change colours and fonts only',
        ranked: 'Show me a few ideas',
        repair: 'Fix problems on this page',
      },
      modeLabel: 'What should AI do?',
      baseStyle: 'Base style',
      compareTitle: 'Compare ideas',
      compareHint:
        'The best match is applied first. Preview another idea and use it if you prefer it.',
      bestMatch: 'Best match',
      idea: 'Idea',
      useIdea: 'Use this idea',
      ideaApplied: 'Idea applied and built.',
      hints: {
        document: 'AI arranges supported blocks in a custom layout from your description.',
        plan: 'AI picks a style from the catalogue and builds a clean page around your content.',
        theme: 'Keep your current layout and let AI choose new colours and fonts.',
        ranked: 'AI proposes a couple of design options; preview them and choose the one you like.',
        repair: 'Fix build problems on the current page without redesigning it.',
      },
      templates: 'Style catalog',
      templateHint: 'Pick a style to apply it to your page with your content.',
      preview: 'Preview with your content',
      templateSearch: 'Search styles',
      templateSearchPlaceholder: 'Try MySpace, clean, Verdana, Christmas…',
      templateFilter: 'Filter styles',
      templateResults: '{count} styles',
      noMatchingTemplates: 'No styles match. Try another search or category.',
      filters: {
        trending: 'Trending',
        all: 'All',
        core: 'Essentials',
        retro: 'Retro',
        modern: 'Modern',
        seasonal: 'Seasonal',
      },
      templateApplied: 'Style applied. You can fine-tune it in Theme or save your page.',
      repairUnavailable: 'Open a page first to repair it.',
    },
    design: {
      open: 'Design layout',
      title: 'Page source',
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
      readonly:
        'This is the exact source of the latest revision — the page currently built on the profile dashboard. It is read-only; use the visual editor to change the page.',
      revision: 'Revision',
      authoring: 'Authoring',
      manifest: 'Manifest',
      copy: 'Copy',
      copied: 'Copied.',
      empty: 'There is no revision yet. Build a page in the visual editor first.',
      openEditor: 'Edit design',
      documentSource: 'Profile document',
      saveAndBuild: 'Save and build',
      documentHint:
        'This is the profile document the page is compiled from. Edit the JSON, then save; the validator checks the schema and the build checks the full policy before the page is replaced.',
      validDocument: 'The document matches the schema.',
      invalidJson: 'The editor does not contain valid JSON.',
      invalidDocument: 'The document does not match the profile document schema.',
      privateNote:
        'Only you can see this page and this revision metadata. Public visitors receive only the rendered page.',
      privateDetails: 'Revision details (private)',
      reset: 'Reload latest revision',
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
      yourPage: 'Pagina ta',
      lastBuilt: 'Ultima compilare',
      previewing: 'Previzualizezi',
      backToCurrent: 'Înapoi la pagina curentă',
      previewLoading: 'Se deschide previzualizarea…',
      viewFull: 'Deschide pagina completă',
      privatePreview: 'Previzualizare privată — doar tu o poți vedea până la publicare.',
      refresh: 'Reîncarcă',
      draftNewer:
        'O schiță mai nouă nu a fost încă compilată cu succes. Pagina de mai jos este ultima compilare reușită.',
      noContent:
        'Încă nu există secțiuni, liste sau fapte. Adaugă-le pentru ca pagina ta să aibă ce afișa.',
      publication: 'Publicare',
      notPublished: 'Nu este publicată încă.',
      published: 'Publicată',
      reviewPublish: 'Verifică și publică',
      validationErrors: 'De rezolvat înainte de publicare',
      validationWarnings: 'De verificat înainte de publicare',
      moderationConsent:
        'Sunt de acord ca această pagină să fie verificată de moderatori AI și umani conform Termenilor.',
      warningsConsent: 'Înțeleg avertismentele și vreau să public totuși.',
      publishNow: 'Publică pagina',
      publishing: 'Se publică…',
      publishedNotice: 'Pagina a fost trimisă spre moderare. Linkul public apare după aprobare.',
      close: 'Închide',
      cancel: 'Anulează',
      retry: 'Încearcă din nou',
      staleContent:
        'Conținutul s-a schimbat după compilarea acestei pagini. Recompilează pagina, apoi publică din nou.',
      pendingAi: 'În verificare AI…',
      pendingHuman: 'Un moderator uman verifică apelul tău…',
      moderationRejected: 'Respinsă de moderarea AI.',
      moderationReason: 'Motiv',
      moderationNote:
        'Un moderator AI verifică pagina mai întâi. Devine publică după aprobare; dacă este respinsă, poți face apel la un moderator uman.',
      appeal: 'Contestă decizia',
      appealHint:
        'Explică de ce decizia este greșită. Pagina și explicația ta ajung la un moderator uman.',
      appealPlaceholder: 'De ce ar trebui publicată această pagină?',
      appealing: 'Se trimite apelul…',
      appealSent: 'Apel trimis. Un moderator uman îl va verifica.',
      history: 'Istoric publicări',
      historyEmpty: 'Încă nu există modificări de publicare.',
      currentVersion: 'Curentă',
      restore: 'Restaurează',
      restoreHint:
        'Restaurarea republică direct o versiune aprobată anterior; copiile mai vechi sunt recompilate din rețeta salvată.',
      restorePrompt: 'Restaurezi această versiune ca pagină publică?',
      restoring: 'Se restaurează…',
      restoredNotice: 'Versiunea a fost restaurată ca pagină publică.',
      cold: 'Se recompilează la restaurare',
      coldHint:
        'Se păstrează doar rețeta salvată; pagina este recompilată când o previzualizezi sau o restaurezi.',
      unpublish: 'Retrage pagina',
      unpublishing: 'Se retrage…',
      unpublishConfirm: 'Retragi pagina publică?',
      publicAddress: 'Nume de utilizator',
      saveHandle: 'Salvează numele de utilizator',
      handleSaved: 'Numele de utilizator a fost actualizat.',
      handleAliasHint: 'Numele anterior redirecționează aici până când altcineva îl revendică.',
      emptyTitle: 'Pagina ta nu este încă generată',
      emptyBody:
        'Proiectează pagina vizual sau descrie-o AI-ului. Fiecare salvare este validată și compilată în pagina afișată aici.',
      openEditor: 'Editează designul',
      editContent: 'Editează conținutul',
      aiTitle: 'Proiectează cu AI',
      aiHint:
        'Descrie aspectul dorit. Numele, bio-ul și conținutul nu sunt trimise niciodată; doar descrierea și aspectul.',
      aiPlaceholder: 'O pagină calmă, verde, inspirată din natură, cu titluri mari serif',
      aiDone: 'Noua pagină este gata.',
      rebuild: 'Recompilează cu conținutul actual',
      rebuilt: 'Pagina a fost recompilată.',
      noRevision: 'Nu există încă un aspect de compilat. Deschide editorul vizual.',
      loadError: 'Pagina nu a putut fi încărcată.',
    },
    create: {
      title: 'Creează-ți profilul',
      subtitle: 'Un singur profil per cont — fă-l al tău.',
      displayName: 'Nume afișat',
      handle: 'Nume de utilizator',
      handleHint: 'Pagina ta va fi la /p/nume-de-utilizator. 3–30 litere mici, cifre sau cratime.',
      handlePlaceholder: 'ex. alex-pop',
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
      links: 'Linkuri',
      linksHint:
        'Doar linkuri https publice. Pagina afișează gazda destinației lângă fiecare etichetă și deschide linkurile într-un tab nou.',
      addLink: 'Adaugă link',
      linkLabel: 'Etichetă',
      linkUrl: 'URL https',
      avatar: 'Fotografie de profil',
      avatarHint:
        'JPEG, PNG sau WebP până la 5 MB. Serverul elimină metadatele și o reconvertește într-un WebP pătrat.',
      uploadAvatar: 'Încarcă fotografia',
      avatarAlt: 'Text alternativ',
      removeAvatar: 'Elimină fotografia',
      avatarProcessing: 'Se procesează fotografia…',
      avatarFailed: 'Fotografia nu a putut fi procesată.',
      avatarSaveHint: 'Alege forma fotografiei din componenta header din editorul vizual.',
      facts: 'Fapte',
      factsHint:
        'O listă scurtă de perechi etichetă și valoare, de exemplu Locație → București sau Limbi → română, engleză.',
      addFact: 'Adaugă grup de fapte',
      factTitle: 'Titlu',
      factLabel: 'Etichetă',
      factValue: 'Valoare',
      addFactItem: 'Adaugă fapt',
      remove: 'Elimină',
      submit: 'Salvează și actualizează pagina',
      submitting: 'Se salvează…',
      updatingPage: 'Salvat. Se actualizează pagina…',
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
      profile: 'Profil',
      content: 'Conținut',
      editor: 'Editor vizual',
      code: 'Cod',
      moderation: 'Moderare',
      theme: 'Comută tema deschisă și închisă',
      skipToContent: 'Sari la conținut',
      menu: 'Deschide meniul',
      closeMenu: 'Închide meniul',
      navigation: 'Meniul contului',
      appearance: 'Aspect',
      language: 'Limbă',
      deleteAccount: 'Șterge contul',
      friends: 'Prieteni',
      pendingFriendRequests: 'Cereri de prietenie în așteptare',
    },
    friends: {
      title: 'Prieteni',
      subtitle:
        'Găsește oameni după nume sau nume de utilizator și gestionează cererile, prieteniile și conturile blocate.',
      findPeople: 'Găsește oameni',
      searchLabel: 'Caută după nume sau nume de utilizator',
      searchPlaceholder: 'ex. Maria sau @maria',
      searchHint: 'Scrie cel puțin 2 caractere pentru a căuta.',
      searching: 'Se caută…',
      noResults: 'Nicio persoană găsită.',
      searchFailed: 'Căutarea nu a reușit. Încearcă din nou.',
      retry: 'Reîncearcă',
      addFriend: 'Adaugă prieten',
      sending: 'Se trimite…',
      requested: 'Cerere trimisă',
      friendsBadge: 'Prieteni',
      incomingRequest: 'Cerere primită',
      blockedBadge: 'Blocat',
      incoming: 'Cereri primite',
      outgoing: 'Cereri trimise',
      friendsList: 'Prietenii tăi',
      blocks: 'Conturi blocate',
      empty: 'Nimic aici încă.',
      accept: 'Acceptă',
      decline: 'Refuză',
      cancel: 'Anulează',
      confirm: 'Confirmă',
      remove: 'Elimină',
      block: 'Blochează',
      unblock: 'Deblochează',
      confirmRemove: 'Elimini acest prieten?',
      confirmBlock: 'Blochezi acest cont? Prietenia și cererile în așteptare se vor elimina.',
      blockHint: 'Blocarea elimină și o prietenie existentă și anulează cererile în așteptare.',
      requestSent: 'Cerere de prietenie trimisă.',
      accepted: 'Cerere de prietenie acceptată.',
      declined: 'Cerere de prietenie refuzată.',
      cancelled: 'Cerere de prietenie anulată.',
      removed: 'Prietenie eliminată.',
      blocked: 'Cont blocat.',
      unblocked: 'Cont deblocat.',
      unknownPerson: 'Utilizator indisponibil',
      actionFailed: 'Ceva nu a mers bine. Încearcă din nou.',
      interactionBlocked: 'Nu poți interacționa cu acest cont.',
      targetUnavailable: 'Acest cont nu mai este disponibil.',
      requestChanged: 'Această cerere nu mai poate fi finalizată. Reîncarcă și încearcă din nou.',
      since: 'Din',
      loadError: 'Nu s-a putut încărca lista de relații.',
    },
    editor: {
      open: 'Editor vizual',
      title: 'Creează-ți pagina',
      subtitle:
        'Alege un stil de pornire sau descrie cum vrei să arate pagina, apoi ajustează detaliile. Previzualizarea se actualizează pe măsură ce editezi.',
      main: 'Coloana principală',
      aside: 'Coloana laterală',
      addComponent: 'Adaugă',
      empty: 'Nicio componentă încă.',
      dragHint: 'Trage un card sau folosește săgețile pentru a reordona.',
      layout: 'Aspect',
      surface: 'Suprafață',
      align: 'Aliniere',
      width: 'Lățime',
      heading: 'Titlu',
      variant: 'Variantă',
      presentation: 'Prezentare',
      columns: 'Coloane',
      divider: 'Separator',
      showTagline: 'Arată sloganul',
      showMood: 'Arată starea',
      avatar: 'Forma fotografiei de profil',
      contentItem: 'Conținut',
      moveUp: 'Sus',
      moveDown: 'Jos',
      toAside: 'În lateral',
      toMain: 'În principal',
      remove: 'Elimină',
      theme: 'Temă',
      palette: 'Culori',
      backgroundKind: 'Fundal',
      backgroundKinds: {
        solid: 'Solid',
        linear: 'Gradient',
        radial: 'Radial',
        pattern: 'Model',
      },
      pattern: 'Model',
      patternInk: 'Culoarea modelului',
      patternScale: 'Mărimea modelului',
      patterns: {
        checker: 'Tabla de șah',
        stars: 'Stele',
        pinstripe: 'Linii fine',
        grid: 'Grilă',
        dots: 'Puncte',
        gingham: 'Gingham',
        diagonal: 'Dungi diagonale',
      },
      patternScales: { small: 'Mică', medium: 'Medie', large: 'Mare' },
      angle: 'Unghi',
      stops: 'Opriri',
      headingFont: 'Font titluri',
      bodyFont: 'Font text',
      scale: 'Mărime text',
      headingWeight: 'Greutate titluri',
      headingCase: 'Majuscule titluri',
      letterSpacing: 'Spațiere litere',
      spacing: 'Spațiere',
      shadow: 'Umbră',
      hover: 'Efect hover',
      radius: 'Rotunjire colțuri',
      borderWidth: 'Grosime bordură',
      borderStyle: 'Stil bordură',
      contrast: 'Avertismente de contrast',
      preview: 'Previzualizare live',
      previewEmpty: 'Adaugă un antet pentru a vedea profilul.',
      save: 'Salvează și compilează',
      saving: 'Se salvează…',
      saved: 'Salvat. Pagina ta este la zi.',
      diagnostics: 'Probleme de compilare',
      fromTemplate: 'Pornit de la un șablon; revizia actuală este cod.',
      fromCurrent: 'Pornit de la aspectul actual.',
      back: 'Înapoi la profil',
      viewProfile: 'Vezi pagina mea',
      presets: 'Stiluri rapide',
      liveHint: 'Fiecare modificare apare imediat în previzualizare.',
      selectComponent: 'Selectează o componentă în Aspect pentru a o edita.',
      editComponent: 'Editează componenta',
      layoutHint:
        'Trage cardurile sau folosește săgețile. Selectează un card pentru a-i edita proprietățile; previzualizarea urmează fiecare modificare.',
      socialWidgets: 'Widgeturi sociale',
      socialWidgetsHint:
        'Prietenii de top, postările recente și cartea de oaspeți vor apărea aici după conectarea serviciilor sociale. Deocamdată pagina ignoră aceste sloturi.',
      socialSlotNames: {
        'top-friends': 'Prieteni de top',
        'recent-posts': 'Postări recente',
        guestbook: 'Carte de oaspeți',
      },
      fallbackError: 'Ceva nu a mers greșit.',
      stylePreviewNote:
        'Alege un stil pentru a-l aplica imediat. Ajustează-l în Temă, apoi salvează și compilează.',
      openBuiltPage: 'Deschide pagina compilată',
      designCode: 'Cod design',
      tabsLabel: 'Secțiunile editorului',
      tabs: {
        styles: 'Stiluri',
        layout: 'Aspect',
        component: 'Bloc selectat',
        theme: 'Temă',
        ai: 'Design AI',
      },
      componentTypes: {
        header: 'Antet',
        about: 'Despre',
        section: 'Secțiune',
        sections: 'Toate secțiunile',
        list: 'Listă',
        facts: 'Fapte',
        links: 'Linkuri',
        divider: 'Separator',
      },
      layouts: {
        single: 'O coloană',
        'two-column': 'Două coloane',
        'sidebar-left': 'Bara laterală în stânga',
        'sidebar-right': 'Bara laterală în dreapta',
      },
      surfaces: { plain: 'Simplu', card: 'Card', outlined: 'Conturat', accent: 'Accent' },
      aligns: { start: 'Început', center: 'Centru', end: 'Sfârșit' },
      widths: { narrow: 'Îngust', normal: 'Normal', wide: 'Lat' },
      variants: { plain: 'Simplu', quote: 'Citat', highlight: 'Evidențiat' },
      listPresentations: { bullets: 'Buline', numbered: 'Numerotat', chips: 'Etichete' },
      factsPresentations: { rows: 'Rânduri', grid: 'Grilă' },
      linksPresentations: { buttons: 'Butoane', list: 'Listă' },
      avatars: { none: 'Fără', circle: 'Cerc', rounded: 'Rotunjit', square: 'Pătrat' },
      dividers: { line: 'Linie', space: 'Spațiu', dots: 'Puncte' },
      paletteLabels: {
        background: 'Fundal pagină',
        surface: 'Suprafață card',
        text: 'Text principal',
        mutedText: 'Text secundar',
        accent: 'Accent',
        accentText: 'Text pe accent',
        border: 'Bordură',
      },
      scales: { compact: 'Compact', normal: 'Normal', large: 'Mare' },
      headingCases: { normal: 'Normal', uppercase: 'Majuscule' },
      letterSpacings: { tight: 'Strâns', normal: 'Normal', wide: 'Lat' },
      spacings: { compact: 'Compact', normal: 'Normal', relaxed: 'Relaxat' },
      shadows: { none: 'Fără', soft: 'Discretă', strong: 'Puternică' },
      hovers: { none: 'Fără', lift: 'Ridicare', accent: 'Bordură accent' },
      borderStyles: { solid: 'Solidă', dashed: 'Întreruptă', dotted: 'Punctată', double: 'Dublă' },
      columnOptions: { '1': 'O coloană', auto: 'Coloane responsive' },
      buildStatuses: {
        queued: 'Se pregătește compilarea…',
        running: 'Se construiește pagina…',
        succeeded: 'Salvat și compilat.',
        failed: 'Compilarea a eșuat.',
        rejected: 'Compilarea a găsit probleme.',
        cancelled: 'Compilare anulată.',
      },
    },
    generation: {
      modes: {
        document: 'Un aspect personalizat',
        plan: 'Un design complet de pagină',
        theme: 'Schimbă doar culorile și fonturile',
        ranked: 'Arată-mi câteva idei',
        repair: 'Repară problemele acestei pagini',
      },
      modeLabel: 'Ce ar trebui să facă AI-ul?',
      baseStyle: 'Stil de bază',
      compareTitle: 'Compară ideile',
      compareHint:
        'Cea mai bună potrivire este aplicată prima. Previzualizează altă idee și folosește-o dacă o preferi.',
      bestMatch: 'Cea mai bună potrivire',
      idea: 'Ideea',
      useIdea: 'Folosește această idee',
      ideaApplied: 'Ideea a fost aplicată și compilată.',
      hints: {
        document:
          'AI-ul aranjează blocurile suportate într-un aspect personalizat pornind de la descrierea ta.',
        plan: 'AI-ul alege un stil din catalog și construiește o pagină curată în jurul conținutului tău.',
        theme: 'Păstrează aspectul actual și lasă AI-ul să aleagă culori și fonturi noi.',
        ranked:
          'AI-ul propune câteva variante de design; previzualizează-le și alege-o pe cea preferată.',
        repair: 'Repară problemele de compilare ale paginii curente fără a o reproiecta.',
      },
      templates: 'Catalog de stiluri',
      templateHint: 'Alege un stil pentru a-l aplica paginii tale cu conținutul tău.',
      preview: 'Previzualizare cu conținutul tău',
      templateSearch: 'Caută stiluri',
      templateSearchPlaceholder: 'Încearcă MySpace, minimalist, Verdana, Crăciun…',
      templateFilter: 'Filtrează stilurile',
      templateResults: '{count} stiluri',
      noMatchingTemplates: 'Niciun stil nu se potrivește. Încearcă altă căutare sau categorie.',
      filters: {
        trending: 'Populare',
        all: 'Toate',
        core: 'Esențiale',
        retro: 'Retro',
        modern: 'Moderne',
        seasonal: 'Sezoniere',
      },
      templateApplied: 'Stil aplicat. Îl poți ajusta în Temă sau salva pagina.',
      repairUnavailable: 'Deschide mai întâi o pagină pentru a o repara.',
    },
    design: {
      open: 'Design aspect',
      title: 'Codul paginii',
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
      readonly:
        'Acesta este codul exact al celei mai recente revizuiri — pagina compilată acum în panoul profilului. Este doar pentru citire; folosește editorul vizual pentru a schimba pagina.',
      revision: 'Revizuire',
      authoring: 'Mod de autorare',
      manifest: 'Manifest',
      copy: 'Copiază',
      copied: 'Copiat.',
      empty: 'Încă nu există nicio revizuire. Creează mai întâi o pagină în editorul vizual.',
      openEditor: 'Editează designul',
      documentSource: 'Document de profil',
      saveAndBuild: 'Salvează și compilează',
      documentHint:
        'Acesta este documentul din care este compilată pagina. Editează JSON-ul, apoi salvează; validatorul verifică schema, iar compilarea verifică întreaga politică înainte ca pagina să fie înlocuită.',
      validDocument: 'Documentul respectă schema.',
      invalidJson: 'Editorul nu conține JSON valid.',
      invalidDocument: 'Documentul nu respectă schema documentului de profil.',
      privateNote:
        'Doar tu poți vedea această pagină și metadatele revizuirii. Vizitatorii publici primesc doar pagina randată.',
      privateDetails: 'Detalii revizuire (privat)',
      reset: 'Reîncarcă ultima revizuire',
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

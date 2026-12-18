const en = {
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
};

const ro: typeof en = {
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
};

export const generationMessages = { en, ro };

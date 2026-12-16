import type {
  Align,
  AvatarShape,
  BackgroundPattern,
  DividerStyle,
  FactsPresentation,
  FontId,
  LayoutKind,
  LinksPresentation,
  ListPresentation,
  PatternScale,
  SectionColumns,
  SectionVariant,
  Surface,
} from './catalog.js';
import type { Theme } from './schema.js';

/**
 * Named, deterministic looks shared by the visual editor and every document-generation mode.
 * Historical entries are accessible interpretations, not claims of pixel-perfect site recreations.
 */
export const TEMPLATE_IDS = [
  'minimal',
  'editorial',
  'sidebar',
  'bold',
  'compact',
  'myspace-classic',
  'hi5-sunshine',
  'scene-queen',
  'emo-notebook',
  'y2k-chrome',
  'pixel-arcade',
  'indie-sleaze',
  'vaporwave',
  'material-cards',
  'clean-creator',
  'neo-brutalist',
  'soft-pastel',
  'dark-luxury',
  'cyber-minimal',
  'christmas-classic',
  'winter-wonderland',
  'cozy-cabin',
  'new-year-spark',
] as const;
export type TemplateId = (typeof TEMPLATE_IDS)[number];
export const TEMPLATE_CATEGORIES = ['core', 'retro', 'modern', 'seasonal'] as const;
export type TemplateCategory = (typeof TEMPLATE_CATEGORIES)[number];

export interface DividerRecipe {
  type: DividerStyle;
  surface: Surface;
}

export interface StyleComposition {
  layout: LayoutKind;
  headerSurface: Surface;
  headerAlign: Align;
  aboutSurface: Surface;
  aboutHeading: string | null;
  contentSurface: Surface;
  sectionVariant: SectionVariant;
  sectionsColumns: SectionColumns;
  listPresentation: ListPresentation;
  factsPresentation: FactsPresentation;
  linksPresentation: LinksPresentation;
  avatar: Exclude<AvatarShape, 'none'>;
  divider: DividerRecipe | null;
  aside: boolean;
  factsFirst: boolean;
}

export interface StylePreset {
  id: TemplateId;
  name: string;
  category: TemplateCategory;
  era: string;
  description: Readonly<Record<'en' | 'ro', string>>;
  tags: readonly string[];
  trending?: boolean;
  defaultTheme: Theme;
  composition: StyleComposition;
}

interface ThemeOptions {
  palette: Theme['palette'];
  headingFont: FontId;
  bodyFont: FontId;
  background?: Theme['background'];
  scale?: Theme['typography']['scale'];
  headingWeight?: Theme['typography']['headingWeight'];
  headingCase?: Theme['typography']['headingCase'];
  letterSpacing?: Theme['typography']['letterSpacing'];
  radius?: Theme['shape']['radius'];
  borderWidth?: Theme['shape']['borderWidth'];
  borderStyle?: Theme['shape']['borderStyle'];
  spacing?: Theme['spacing'];
  shadow?: Theme['shadow'];
  hover?: Theme['hover'];
}

const theme = (options: ThemeOptions): Theme => ({
  palette: options.palette,
  background: options.background ?? { kind: 'solid' },
  typography: {
    headingFont: options.headingFont,
    bodyFont: options.bodyFont,
    scale: options.scale ?? 'normal',
    headingWeight: options.headingWeight ?? 700,
    headingCase: options.headingCase ?? 'normal',
    letterSpacing: options.letterSpacing ?? 'normal',
  },
  shape: {
    radius: options.radius ?? 8,
    borderWidth: options.borderWidth ?? 1,
    borderStyle: options.borderStyle ?? 'solid',
  },
  spacing: options.spacing ?? 'normal',
  shadow: options.shadow ?? 'none',
  hover: options.hover ?? 'accent',
});

const composition = (options: Partial<StyleComposition> = {}): StyleComposition => ({
  layout: 'single',
  headerSurface: 'plain',
  headerAlign: 'start',
  aboutSurface: 'card',
  aboutHeading: null,
  contentSurface: 'plain',
  sectionVariant: 'plain',
  sectionsColumns: '1',
  listPresentation: 'bullets',
  factsPresentation: 'rows',
  linksPresentation: 'buttons',
  avatar: 'circle',
  divider: null,
  aside: false,
  factsFirst: false,
  ...options,
});

const linear = (angle: number, from: string, to: string): Theme['background'] => ({
  kind: 'linear',
  angle,
  stops: [
    { color: from, at: 0 },
    { color: to, at: 100 },
  ],
});

const radial = (from: string, to: string): Theme['background'] => ({
  kind: 'radial',
  stops: [
    { color: from, at: 0 },
    { color: to, at: 100 },
  ],
});

const pattern = (
  name: BackgroundPattern,
  ink: string,
  scale: PatternScale,
): Theme['background'] => ({
  kind: 'pattern',
  pattern: name,
  ink,
  scale,
});

export const STYLE_CATALOG: readonly StylePreset[] = [
  {
    id: 'minimal',
    name: 'Minimal',
    category: 'core',
    era: 'Timeless',
    description: {
      en: 'A quiet single column with generous reading space and very little decoration.',
      ro: 'O coloană simplă, cu spațiu generos pentru lectură și puțină decorațiune.',
    },
    tags: ['clean', 'simple', 'green', 'editorial'],
    defaultTheme: theme({
      palette: {
        background: '#f7f5f0',
        surface: '#ffffff',
        text: '#1f1c18',
        mutedText: '#5f5a53',
        accent: '#1f5f4a',
        accentText: '#ffffff',
        border: '#d9d3c8',
      },
      headingFont: 'serif-classic',
      bodyFont: 'system-sans',
      radius: 12,
      shadow: 'soft',
      hover: 'lift',
    }),
    composition: composition(),
  },
  {
    id: 'editorial',
    name: 'Editorial',
    category: 'core',
    era: 'Timeless',
    description: {
      en: 'A magazine-like column with a fine divider, serif headings and a calm reading rhythm.',
      ro: 'O coloană de revistă, cu separator fin, titluri serif și ritm de lectură calm.',
    },
    tags: ['magazine', 'newspaper', 'serif', 'paper'],
    defaultTheme: theme({
      palette: {
        background: '#fbfbf9',
        surface: '#ffffff',
        text: '#20201e',
        mutedText: '#5c5c58',
        accent: '#7a3e1d',
        accentText: '#ffffff',
        border: '#e2e1dc',
      },
      headingFont: 'slab',
      bodyFont: 'serif-classic',
      scale: 'compact',
      letterSpacing: 'tight',
      radius: 4,
      spacing: 'compact',
      hover: 'none',
    }),
    composition: composition({
      aboutHeading: 'About',
      listPresentation: 'numbered',
      divider: { type: 'line', surface: 'plain' },
    }),
  },
  {
    id: 'sidebar',
    name: 'Sidebar',
    category: 'core',
    era: 'Timeless',
    description: {
      en: 'A reading column with facts and links in a side panel for detailed profiles.',
      ro: 'O coloană de lectură cu fapte și linkuri într-un panou lateral pentru profiluri detaliate.',
    },
    tags: ['portfolio', 'resume', 'professional', 'two-column'],
    defaultTheme: theme({
      palette: {
        background: '#eef2f4',
        surface: '#ffffff',
        text: '#17212b',
        mutedText: '#55606b',
        accent: '#1d4e89',
        accentText: '#ffffff',
        border: '#c7d2da',
      },
      background: linear(160, '#eef2f4', '#dce7ee'),
      headingFont: 'serif-modern',
      bodyFont: 'humanist-sans',
      headingWeight: 600,
      radius: 8,
      spacing: 'relaxed',
      shadow: 'soft',
    }),
    composition: composition({ layout: 'sidebar-right', aboutHeading: 'About', aside: true }),
  },
  {
    id: 'bold',
    name: 'Bold',
    category: 'core',
    era: '2020s',
    description: {
      en: 'A high-contrast dark page with uppercase headings, accent blocks and strong spacing.',
      ro: 'O pagină întunecată cu contrast puternic, titluri majuscule, accente și spațiere fermă.',
    },
    tags: ['dark', 'contrast', 'statement', 'yellow'],
    trending: true,
    defaultTheme: theme({
      palette: {
        background: '#141413',
        surface: '#1e1d1b',
        text: '#f5f2ea',
        mutedText: '#b8b1a6',
        accent: '#ffd166',
        accentText: '#1a1a1a',
        border: '#3a3733',
      },
      background: radial('#262420', '#141413'),
      headingFont: 'geometric-sans',
      bodyFont: 'system-sans',
      scale: 'large',
      headingWeight: 800,
      headingCase: 'uppercase',
      letterSpacing: 'wide',
      radius: 0,
      borderWidth: 2,
      shadow: 'strong',
      hover: 'lift',
    }),
    composition: composition({
      aboutHeading: 'About',
      sectionVariant: 'highlight',
      listPresentation: 'chips',
      divider: { type: 'line', surface: 'plain' },
    }),
  },
  {
    id: 'compact',
    name: 'Compact',
    category: 'core',
    era: '2020s',
    description: {
      en: 'A dense, friendly layout for short profiles, with facts and lists before sections.',
      ro: 'Un aspect dens și prietenos pentru profiluri scurte, cu fapte și liste înaintea secțiunilor.',
    },
    tags: ['dense', 'rounded', 'teal', 'short'],
    defaultTheme: theme({
      palette: {
        background: '#f2f6f7',
        surface: '#ffffff',
        text: '#1b2a2f',
        mutedText: '#53666c',
        accent: '#2a6f74',
        accentText: '#ffffff',
        border: '#cfdde0',
      },
      headingFont: 'rounded',
      bodyFont: 'system-sans',
      headingWeight: 600,
      radius: 24,
      borderWidth: 0,
      spacing: 'compact',
    }),
    composition: composition({
      listPresentation: 'chips',
      factsFirst: true,
    }),
  },
  {
    id: 'myspace-classic',
    name: 'MySpace Classic',
    category: 'retro',
    era: '2003–2008',
    description: {
      en: 'Early social-profile blue with a pale checkerboard backdrop, compact Verdana-type text, boxed panels and a square avatar.',
      ro: 'Albastru de profil social clasic cu fundal în carouri pal, text compact tip Verdana, panouri încadrate și avatar pătrat.',
    },
    tags: ['myspace', '2000s', 'blue', 'verdana', 'checkerboard', 'boxed'],
    trending: true,
    defaultTheme: theme({
      palette: {
        background: '#e5e5e5',
        surface: '#ffffff',
        text: '#1f2933',
        mutedText: '#4b5563',
        accent: '#003399',
        accentText: '#ffffff',
        border: '#6699cc',
      },
      background: pattern('checker', '#c9d4e8', 'medium'),
      headingFont: 'legacy-sans',
      bodyFont: 'legacy-sans',
      scale: 'compact',
      headingWeight: 700,
      radius: 0,
      spacing: 'compact',
      hover: 'none',
    }),
    composition: composition({
      headerSurface: 'accent',
      aboutSurface: 'card',
      contentSurface: 'outlined',
      avatar: 'square',
      divider: { type: 'line', surface: 'outlined' },
    }),
  },
  {
    id: 'hi5-sunshine',
    name: 'hi5 Sunshine',
    category: 'retro',
    era: '2004–2009',
    description: {
      en: 'A sunny early-social look with gingham, warm panels, orange accents and friendly compact type.',
      ro: 'Un aspect solar de rețea socială veche, cu gingham, panouri calde, accente portocalii și text compact.',
    },
    tags: ['hi5', '2000s', 'orange', 'yellow', 'gingham', 'verdana'],
    defaultTheme: theme({
      palette: {
        background: '#ececec',
        surface: '#ffffff',
        text: '#292524',
        mutedText: '#57534e',
        accent: '#a63f00',
        accentText: '#ffffff',
        border: '#bbbbbb',
      },
      background: pattern('gingham', '#e08a3c', 'medium'),
      headingFont: 'legacy-sans',
      bodyFont: 'legacy-sans',
      scale: 'compact',
      headingWeight: 700,
      radius: 4,
      borderWidth: 2,
      spacing: 'compact',
      hover: 'none',
    }),
    composition: composition({
      headerAlign: 'center',
      contentSurface: 'card',
      avatar: 'rounded',
      divider: { type: 'dots', surface: 'plain' },
    }),
  },
  {
    id: 'scene-queen',
    name: 'Scene Queen',
    category: 'retro',
    era: '2006–2011',
    description: {
      en: 'Black and plum checkerboard, hot pink and cyan accents with loud display type, dotted borders and unapologetic energy.',
      ro: 'Checkerboard negru și mov, roz aprins și cyan, cu litere expresive, borduri punctate și energie maximă.',
    },
    tags: ['scene', 'emo', 'neon', 'pink', 'checkerboard', '2000s'],
    trending: true,
    defaultTheme: theme({
      palette: {
        background: '#100010',
        surface: '#1c071c',
        text: '#fff4fd',
        mutedText: '#e2b8d9',
        accent: '#ff2d95',
        accentText: '#140014',
        border: '#00c2d1',
      },
      background: pattern('checker', '#3a0a34', 'large'),
      headingFont: 'display-impact',
      bodyFont: 'legacy-sans',
      headingWeight: 800,
      headingCase: 'uppercase',
      letterSpacing: 'wide',
      radius: 0,
      borderWidth: 2,
      borderStyle: 'dotted',
      shadow: 'strong',
      hover: 'none',
    }),
    composition: composition({
      headerSurface: 'accent',
      headerAlign: 'center',
      contentSurface: 'outlined',
      sectionVariant: 'highlight',
      listPresentation: 'chips',
      avatar: 'square',
      divider: { type: 'dots', surface: 'plain' },
    }),
  },
  {
    id: 'emo-notebook',
    name: 'Emo Notebook',
    category: 'retro',
    era: '2005–2012',
    description: {
      en: 'A moody charcoal-and-burgundy diary on a graph-paper grid with handwritten headings and dashed notebook rules.',
      ro: 'Un jurnal melancholic în gri-cărbune și burgundy, cu fundal de caiet grilat, titluri handwritten și linii întrerupte.',
    },
    tags: ['emo', 'diary', 'handwritten', 'dark', 'grid', '2000s'],
    defaultTheme: theme({
      palette: {
        background: '#17141c',
        surface: '#24202b',
        text: '#f4edf5',
        mutedText: '#c9b8cc',
        accent: '#b8324a',
        accentText: '#ffffff',
        border: '#77657e',
      },
      background: pattern('grid', '#3c3247', 'small'),
      headingFont: 'handwritten',
      bodyFont: 'serif-classic',
      headingWeight: 600,
      radius: 4,
      borderStyle: 'dashed',
      spacing: 'relaxed',
      hover: 'none',
    }),
    composition: composition({
      contentSurface: 'outlined',
      sectionVariant: 'quote',
      listPresentation: 'numbered',
      divider: { type: 'line', surface: 'plain' },
    }),
  },
  {
    id: 'y2k-chrome',
    name: 'Y2K Chrome',
    category: 'retro',
    era: '1999–2004',
    description: {
      en: 'Silvery lavender grid, cool blue accents and optimistic turn-of-the-millennium geometry.',
      ro: 'Grilă argintie și lavandă, accente albastre și geometrie optimistă de la începutul anilor 2000.',
    },
    tags: ['y2k', 'chrome', 'silver', 'lavender', 'grid', 'futuristic'],
    trending: true,
    defaultTheme: theme({
      palette: {
        background: '#e7e9f5',
        surface: '#f8f7ff',
        text: '#171528',
        mutedText: '#514f68',
        accent: '#5546a8',
        accentText: '#ffffff',
        border: '#7f86a8',
      },
      background: pattern('grid', '#aeb8dc', 'medium'),
      headingFont: 'geometric-sans',
      bodyFont: 'legacy-sans',
      scale: 'large',
      headingWeight: 600,
      radius: 16,
      borderWidth: 2,
      shadow: 'soft',
      hover: 'lift',
    }),
    composition: composition({
      headerAlign: 'center',
      contentSurface: 'card',
      listPresentation: 'chips',
      avatar: 'rounded',
      divider: { type: 'dots', surface: 'card' },
    }),
  },
  {
    id: 'pixel-arcade',
    name: 'Pixel Arcade',
    category: 'retro',
    era: '2000s · retro gaming',
    description: {
      en: 'A dark arcade profile with terminal-like type, a phosphor green grid and crisp square panels.',
      ro: 'Un profil de arcade întunecat, cu litere de terminal, grilă verde fosforescent și panouri pătrate.',
    },
    tags: ['pixel', 'gaming', 'terminal', 'monospace', 'grid', 'green'],
    defaultTheme: theme({
      palette: {
        background: '#07120f',
        surface: '#0d211b',
        text: '#d8ffe9',
        mutedText: '#9fd7b4',
        accent: '#8cff00',
        accentText: '#07120f',
        border: '#2f855a',
      },
      background: pattern('grid', '#173a2a', 'medium'),
      headingFont: 'pixel-mono',
      bodyFont: 'pixel-mono',
      scale: 'compact',
      headingWeight: 700,
      headingCase: 'uppercase',
      radius: 0,
      borderWidth: 2,
      hover: 'none',
    }),
    composition: composition({
      contentSurface: 'outlined',
      listPresentation: 'chips',
      factsPresentation: 'grid',
      avatar: 'square',
      divider: { type: 'line', surface: 'accent' },
    }),
  },
  {
    id: 'indie-sleaze',
    name: 'Indie Sleaze',
    category: 'retro',
    era: '2008–2014',
    description: {
      en: 'Flash-photography contrast, off-white diagonal-striped paper, condensed headlines and a rebellious red accent.',
      ro: 'Contrast de fotografie cu bliț, hârtie alb murdar cu dungi diagonale, titluri condensate și un accent roșu rebel.',
    },
    tags: ['indie', '2010s', 'grunge', 'editorial', 'stripes', 'red'],
    defaultTheme: theme({
      palette: {
        background: '#ece7df',
        surface: '#f8f5ef',
        text: '#191817',
        mutedText: '#57534e',
        accent: '#a30f27',
        accentText: '#ffffff',
        border: '#292524',
      },
      background: pattern('diagonal', '#d6c9b8', 'medium'),
      headingFont: 'display-impact',
      bodyFont: 'mono',
      headingCase: 'uppercase',
      letterSpacing: 'tight',
      radius: 0,
      borderWidth: 2,
      spacing: 'compact',
      hover: 'none',
    }),
    composition: composition({
      aboutHeading: 'About',
      contentSurface: 'outlined',
      sectionVariant: 'quote',
      listPresentation: 'numbered',
      avatar: 'square',
      divider: { type: 'space', surface: 'plain' },
    }),
  },
  {
    id: 'vaporwave',
    name: 'Vaporwave',
    category: 'retro',
    era: '2010s · 80s/90s nostalgia',
    description: {
      en: 'Purple grid atmosphere, cyan accents and pink details inspired by nostalgic net art.',
      ro: 'Atmosferă mov cu grilă, accente cyan și detalii roz inspirate de net art nostalgic.',
    },
    tags: ['vaporwave', 'synthwave', '2010s', 'grid', 'cyan', 'purple'],
    trending: true,
    defaultTheme: theme({
      palette: {
        background: '#241147',
        surface: '#2c1850',
        text: '#fff5fd',
        mutedText: '#d4b5e7',
        accent: '#63f3e4',
        accentText: '#10212a',
        border: '#ff71ce',
      },
      background: pattern('grid', '#4a2a72', 'large'),
      headingFont: 'serif-modern',
      bodyFont: 'geometric-sans',
      headingWeight: 600,
      headingCase: 'uppercase',
      letterSpacing: 'wide',
      radius: 4,
      borderWidth: 2,
      shadow: 'strong',
      hover: 'none',
    }),
    composition: composition({
      headerAlign: 'center',
      contentSurface: 'card',
      listPresentation: 'chips',
      divider: { type: 'dots', surface: 'accent' },
    }),
  },
  {
    id: 'material-cards',
    name: 'Material Cards',
    category: 'modern',
    era: '2014–2018',
    description: {
      en: 'Mobile-era cards with a subtle dotted backdrop, indigo accents, simple chips and lightweight dividers.',
      ro: 'Carduri din era mobilă, cu fundal discret cu puncte, accente indigo, chips-uri simple și separatoare discrete.',
    },
    tags: ['material', 'mobile', 'cards', 'dots', 'indigo', '2010s'],
    defaultTheme: theme({
      palette: {
        background: '#fafafa',
        surface: '#ffffff',
        text: '#212121',
        mutedText: '#5f6368',
        accent: '#3f51b5',
        accentText: '#ffffff',
        border: '#e0e0e0',
      },
      background: pattern('dots', '#e8eaf6', 'large'),
      headingFont: 'humanist-sans',
      bodyFont: 'humanist-sans',
      headingWeight: 600,
      radius: 12,
      shadow: 'soft',
      hover: 'lift',
    }),
    composition: composition({
      contentSurface: 'card',
      listPresentation: 'chips',
      divider: { type: 'line', surface: 'plain' },
    }),
  },
  {
    id: 'clean-creator',
    name: 'Clean Creator',
    category: 'modern',
    era: '2020s',
    description: {
      en: 'A focused creator page with crisp system type, one blue accent and clutter-free spacing.',
      ro: 'O pagină de creator concentrată, cu font de sistem clar, un accent albastru și spațiu aerisit.',
    },
    tags: ['clean', 'creator', 'minimal', 'blue', 'modern'],
    trending: true,
    defaultTheme: theme({
      palette: {
        background: '#f8fafc',
        surface: '#ffffff',
        text: '#172033',
        mutedText: '#526075',
        accent: '#2563eb',
        accentText: '#ffffff',
        border: '#d7dee8',
      },
      headingFont: 'system-sans',
      bodyFont: 'system-sans',
      headingWeight: 700,
      letterSpacing: 'tight',
      radius: 12,
      spacing: 'relaxed',
      shadow: 'soft',
      hover: 'lift',
    }),
    composition: composition({
      contentSurface: 'plain',
      listPresentation: 'chips',
      divider: { type: 'space', surface: 'plain' },
    }),
  },
  {
    id: 'neo-brutalist',
    name: 'Neo Brutalist',
    category: 'modern',
    era: '2020s',
    description: {
      en: 'Playful yellow graph-paper grid, pink blocks, thick black outlines, square corners and bold uppercase type.',
      ro: 'Grilă veselă galbenă, blocuri roz, contururi negre groase, colțuri drepte și titluri majuscule.',
    },
    tags: ['brutalist', 'bold', 'yellow', 'pink', 'grid', 'modern'],
    trending: true,
    defaultTheme: theme({
      palette: {
        background: '#fff7d6',
        surface: '#fffef5',
        text: '#171717',
        mutedText: '#525252',
        accent: '#ff5c8a',
        accentText: '#171717',
        border: '#171717',
      },
      background: pattern('grid', '#efd489', 'medium'),
      headingFont: 'display-impact',
      bodyFont: 'humanist-sans',
      headingWeight: 800,
      headingCase: 'uppercase',
      radius: 0,
      borderWidth: 4,
      shadow: 'strong',
      hover: 'lift',
    }),
    composition: composition({
      headerSurface: 'accent',
      contentSurface: 'card',
      listPresentation: 'chips',
      factsPresentation: 'grid',
      avatar: 'square',
      divider: { type: 'line', surface: 'accent' },
    }),
  },
  {
    id: 'soft-pastel',
    name: 'Soft Pastel',
    category: 'modern',
    era: '2020s',
    description: {
      en: 'A gentle blush polka-dot backdrop with rounded cards, friendly type and calm decoration.',
      ro: 'Un fundal delicat roz cu puncte, carduri rotunjite, font prietenos și decorațiuni calme.',
    },
    tags: ['pastel', 'soft', 'rounded', 'dots', 'cozy', 'modern'],
    trending: true,
    defaultTheme: theme({
      palette: {
        background: '#f8e8f1',
        surface: '#fffafc',
        text: '#3f3540',
        mutedText: '#6f626c',
        accent: '#8b4f78',
        accentText: '#ffffff',
        border: '#d8b9cc',
      },
      background: pattern('dots', '#e3c8d8', 'large'),
      headingFont: 'rounded',
      bodyFont: 'rounded',
      headingWeight: 600,
      radius: 24,
      spacing: 'relaxed',
      shadow: 'soft',
      hover: 'lift',
    }),
    composition: composition({
      headerAlign: 'center',
      contentSurface: 'card',
      listPresentation: 'chips',
      divider: { type: 'dots', surface: 'plain' },
    }),
  },
  {
    id: 'dark-luxury',
    name: 'Dark Luxury',
    category: 'modern',
    era: '2020s',
    description: {
      en: 'Near-black starry backdrop, warm metallic accents and elegant editorial typography.',
      ro: 'Fundal aproape negru cu stele, accente metalice calde și tipografie editorială elegantă.',
    },
    tags: ['luxury', 'dark', 'stars', 'gold', 'serif', 'elegant'],
    defaultTheme: theme({
      palette: {
        background: '#0c0c0d',
        surface: '#191817',
        text: '#f6f0e4',
        mutedText: '#c8bda9',
        accent: '#d4af37',
        accentText: '#1b1607',
        border: '#6b5a2e',
      },
      background: pattern('stars', '#6b5a2e', 'large'),
      headingFont: 'serif-modern',
      bodyFont: 'humanist-sans',
      headingWeight: 400,
      letterSpacing: 'wide',
      radius: 4,
      spacing: 'relaxed',
      shadow: 'strong',
    }),
    composition: composition({
      aboutHeading: 'About',
      contentSurface: 'outlined',
      sectionVariant: 'quote',
      divider: { type: 'line', surface: 'outlined' },
    }),
  },
  {
    id: 'cyber-minimal',
    name: 'Cyber Minimal',
    category: 'modern',
    era: '2020s',
    description: {
      en: 'A restrained terminal aesthetic with a faint grid, lime accents, crisp outlines and readable monospace details.',
      ro: 'O estetică de terminal reținută, cu grilă discretă, accente lime, contururi clare și detalii monospace lizibile.',
    },
    tags: ['cyber', 'terminal', 'dark', 'grid', 'lime', 'monospace'],
    defaultTheme: theme({
      palette: {
        background: '#050705',
        surface: '#0d120e',
        text: '#e6ffe9',
        mutedText: '#a3c2a9',
        accent: '#b6ff2e',
        accentText: '#0a1305',
        border: '#315b38',
      },
      background: pattern('grid', '#16351c', 'small'),
      headingFont: 'mono',
      bodyFont: 'system-sans',
      headingWeight: 600,
      headingCase: 'uppercase',
      letterSpacing: 'wide',
      radius: 4,
      borderWidth: 1,
      spacing: 'compact',
    }),
    composition: composition({
      contentSurface: 'outlined',
      listPresentation: 'chips',
      factsPresentation: 'grid',
      avatar: 'square',
      divider: { type: 'dots', surface: 'accent' },
    }),
  },
  {
    id: 'christmas-classic',
    name: 'Christmas Classic',
    category: 'seasonal',
    era: 'Winter holidays',
    description: {
      en: 'Cranberry red with gold stars, warm cream text and traditional serif headings.',
      ro: 'Roșu de cranberry cu stele aurii, text crem cald și titluri serif tradiționale.',
    },
    tags: ['christmas', 'festive', 'stars', 'cranberry', 'holiday'],
    trending: true,
    defaultTheme: theme({
      palette: {
        background: '#7d1423',
        surface: '#9c2233',
        text: '#fff8ec',
        mutedText: '#f2d7cf',
        accent: '#f2c14e',
        accentText: '#3b1206',
        border: '#d99a5b',
      },
      background: pattern('stars', '#f2c14e', 'large'),
      headingFont: 'serif-classic',
      bodyFont: 'humanist-sans',
      headingWeight: 700,
      radius: 12,
      borderWidth: 2,
      spacing: 'relaxed',
      shadow: 'soft',
      hover: 'lift',
    }),
    composition: composition({
      headerAlign: 'center',
      contentSurface: 'card',
      sectionVariant: 'highlight',
      divider: { type: 'dots', surface: 'accent' },
    }),
  },
  {
    id: 'winter-wonderland',
    name: 'Winter Wonderland',
    category: 'seasonal',
    era: 'Winter holidays',
    description: {
      en: 'Icy blue starry backdrop, snow-white cards and silver-blue details without distracting animation.',
      ro: 'Fundal albastru înghețat cu stele, carduri alb de zăpadă și detalii argintii fără animații deranjante.',
    },
    tags: ['winter', 'snow', 'ice', 'stars', 'blue', 'holiday'],
    trending: true,
    defaultTheme: theme({
      palette: {
        background: '#e8f4fb',
        surface: '#f8fcff',
        text: '#15283b',
        mutedText: '#4d6478',
        accent: '#285b8f',
        accentText: '#ffffff',
        border: '#89a9c2',
      },
      background: pattern('stars', '#b9d4e8', 'large'),
      headingFont: 'serif-modern',
      bodyFont: 'system-sans',
      headingWeight: 600,
      radius: 24,
      spacing: 'relaxed',
      shadow: 'soft',
      hover: 'none',
    }),
    composition: composition({
      headerAlign: 'center',
      contentSurface: 'card',
      listPresentation: 'chips',
      divider: { type: 'dots', surface: 'card' },
    }),
  },
  {
    id: 'cozy-cabin',
    name: 'Cozy Cabin',
    category: 'seasonal',
    era: 'Winter holidays',
    description: {
      en: 'Warm cocoa, cream and terracotta gingham with sturdy serif type for a fireside holiday mood.',
      ro: 'Cacao caldă, crem și teracotă în carouri fine, cu font serif solid pentru o atmosferă de sărbători la cămin.',
    },
    tags: ['cozy', 'cabin', 'christmas', 'gingham', 'terracotta', 'warm'],
    trending: true,
    defaultTheme: theme({
      palette: {
        background: '#f2e4cf',
        surface: '#fff7e9',
        text: '#35251b',
        mutedText: '#6b5546',
        accent: '#8b3f2f',
        accentText: '#ffffff',
        border: '#b88763',
      },
      background: pattern('gingham', '#b88763', 'medium'),
      headingFont: 'slab',
      bodyFont: 'serif-classic',
      headingWeight: 700,
      radius: 8,
      borderWidth: 2,
      spacing: 'relaxed',
      shadow: 'soft',
      hover: 'none',
    }),
    composition: composition({
      contentSurface: 'card',
      sectionVariant: 'quote',
      listPresentation: 'numbered',
      divider: { type: 'line', surface: 'card' },
    }),
  },
  {
    id: 'new-year-spark',
    name: 'New Year Spark',
    category: 'seasonal',
    era: 'New Year',
    description: {
      en: 'Midnight navy with gold stars, celebratory gold type and static confetti-like dot dividers.',
      ro: 'Bleumarin de miezul nopții cu stele aurii, tipografie festivă elegantă și separatoare punctate statice.',
    },
    tags: ['new year', 'party', 'midnight', 'stars', 'gold', 'celebration'],
    trending: true,
    defaultTheme: theme({
      palette: {
        background: '#090b18',
        surface: '#171b31',
        text: '#fff8dc',
        mutedText: '#d1c9ac',
        accent: '#f2c14e',
        accentText: '#221a05',
        border: '#8f7a3e',
      },
      background: pattern('stars', '#f2c14e', 'large'),
      headingFont: 'serif-modern',
      bodyFont: 'geometric-sans',
      scale: 'large',
      headingWeight: 600,
      headingCase: 'uppercase',
      letterSpacing: 'wide',
      radius: 12,
      borderWidth: 2,
      shadow: 'strong',
      hover: 'lift',
    }),
    composition: composition({
      headerAlign: 'center',
      contentSurface: 'outlined',
      listPresentation: 'chips',
      divider: { type: 'dots', surface: 'accent' },
    }),
  },
];

/** How every composition field maps to document components; shared by prompts and tests. */
export const COMPOSITION_GUIDE: Readonly<Record<keyof StyleComposition, string>> = Object.freeze({
  layout: 'layout.kind for the page',
  headerSurface: 'style.surface of the header component',
  headerAlign: 'style.align of the header component',
  aboutSurface: 'style.surface of the about component',
  aboutHeading: 'optional about.heading text; null omits the heading',
  contentSurface: 'style.surface of the sections, section, list, facts and links components',
  sectionVariant: 'variant of section and sections components',
  sectionsColumns: 'columns of the sections component',
  listPresentation: 'presentation of list components',
  factsPresentation: 'presentation of the facts component',
  linksPresentation: 'presentation of the links component',
  avatar: 'avatar shape for the header when content has an avatar; otherwise use "none"',
  divider: 'divider style and style.surface, or null when no divider is placed',
  aside:
    'when true, facts and links go in layout.regions.aside; only with a layout that has an aside',
  factsFirst:
    'when true, order facts and lists before sections; otherwise divider, sections, lists, facts',
});

/** Exact component recipe summary used in prompts and previews; every field is included. */
export function describeComposition(recipe: StyleComposition): string {
  return (
    Object.entries(recipe) as [keyof StyleComposition, StyleComposition[keyof StyleComposition]][]
  )
    .map(([key, value]) => {
      if (value === null) return `${key}=none`;
      if (typeof value === 'object' && 'type' in value && 'surface' in value)
        return `${key}=${value.type}/${value.surface}`;
      return `${key}=${String(value)}`;
    })
    .join('; ');
}

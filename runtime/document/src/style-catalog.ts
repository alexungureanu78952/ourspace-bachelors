import type {
  Align,
  AvatarShape,
  DividerStyle,
  FactsPresentation,
  FontId,
  LayoutKind,
  LinksPresentation,
  ListPresentation,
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
export type TemplateCategory = 'core' | 'retro' | 'modern' | 'seasonal';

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
  sectionsColumns: '1' | 'auto';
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
      en: 'Early social-profile blue, compact Verdana-type text, boxed panels and a square avatar.',
      ro: 'Albastru de profil social clasic, text compact tip Verdana, panouri încadrate și avatar pătrat.',
    },
    tags: ['myspace', '2000s', 'blue', 'verdana', 'boxed'],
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
      en: 'A sunny early-social look with warm panels, orange accents and friendly compact type.',
      ro: 'Un aspect solar de rețea socială veche, cu panouri calde, accente portocalii și text compact.',
    },
    tags: ['hi5', '2000s', 'orange', 'yellow', 'verdana'],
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
      background: linear(160, '#ececec', '#f8f6e5'),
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
      en: 'Black, hot pink and cyan with loud display type, dotted borders and unapologetic energy.',
      ro: 'Negru, roz aprins și cyan, cu litere expresive, borduri punctate și energie maximă.',
    },
    tags: ['scene', 'emo', 'neon', 'pink', '2000s'],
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
      background: radial('#33052d', '#100010'),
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
      en: 'A moody charcoal-and-burgundy diary with handwritten headings and dashed notebook rules.',
      ro: 'Un jurnal melancholic în gri-cărbune și burgundy, cu titluri handwritten și linii întrerupte.',
    },
    tags: ['emo', 'diary', 'handwritten', 'dark', '2000s'],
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
      en: 'Silvery lavender gradients, cool blue accents and optimistic turn-of-the-millennium geometry.',
      ro: 'Gradienți argintii și lavandă, accente albastre și geometrie optimistă de la începutul anilor 2000.',
    },
    tags: ['y2k', 'chrome', 'silver', 'lavender', 'futuristic'],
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
      background: linear(135, '#f2f3fa', '#b9c9e5'),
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
      en: 'A dark arcade profile with terminal-like type, phosphor green and crisp square panels.',
      ro: 'Un profil de arcade întunecat, cu litere de terminal, verde fosforescent și panouri pătrate.',
    },
    tags: ['pixel', 'gaming', 'terminal', 'monospace', 'green'],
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
      en: 'Flash-photography contrast, off-white newsprint, condensed headlines and a rebellious red accent.',
      ro: 'Contrast de fotografie cu bliț, hârtie alb murdar, titluri condensate și un accent roșu rebel.',
    },
    tags: ['indie', '2010s', 'grunge', 'editorial', 'red'],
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
      en: 'Purple-to-teal atmosphere, cyan accents and pink details inspired by nostalgic net art.',
      ro: 'Atmosferă mov-turcoaz, accente cyan și detalii roz inspirate de net art nostalgic.',
    },
    tags: ['vaporwave', 'synthwave', '2010s', 'cyan', 'purple'],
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
      background: linear(145, '#32145f', '#0e3a53'),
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
      en: 'Mobile-era cards with indigo accents, simple chips and lightweight dividers.',
      ro: 'Carduri din era mobilă, cu accente indigo, chips-uri simple și separatoare discrete.',
    },
    tags: ['material', 'mobile', 'cards', 'indigo', '2010s'],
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
      en: 'Playful yellow and pink blocks, thick black outlines, square corners and bold uppercase type.',
      ro: 'Blocuri vesele galbene și roz, contururi negre groase, colțuri drepte și titluri majuscule.',
    },
    tags: ['brutalist', 'bold', 'yellow', 'pink', 'modern'],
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
      en: 'A gentle blush-and-mint gradient with rounded cards, friendly type and calm decoration.',
      ro: 'Un gradient delicat roz și mentă, cu carduri rotunjite, font prietenos și decorațiuni calme.',
    },
    tags: ['pastel', 'soft', 'rounded', 'cozy', 'modern'],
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
      background: linear(145, '#f8e8f1', '#dcefe7'),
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
      en: 'Near-black surfaces, warm metallic accents and elegant editorial typography.',
      ro: 'Suprafețe aproape negre, accente metalice calde și tipografie editorială elegantă.',
    },
    tags: ['luxury', 'dark', 'gold', 'serif', 'elegant'],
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
      background: radial('#242016', '#0c0c0d'),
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
      en: 'A restrained terminal aesthetic with lime accents, crisp outlines and readable monospace details.',
      ro: 'O estetică de terminal reținută, cu accente lime, contururi clare și detalii monospace lizibile.',
    },
    tags: ['cyber', 'terminal', 'dark', 'lime', 'monospace'],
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
      en: 'Evergreen, cranberry and warm cream with traditional serif headings and festive dotted breaks.',
      ro: 'Verde brad, cranberry și crem cald, cu titluri serif tradiționale și separatoare punctate festive.',
    },
    tags: ['christmas', 'festive', 'evergreen', 'cranberry', 'holiday'],
    trending: true,
    defaultTheme: theme({
      palette: {
        background: '#f3f6ec',
        surface: '#fffdf6',
        text: '#17351f',
        mutedText: '#4e6250',
        accent: '#9d2235',
        accentText: '#ffffff',
        border: '#b4464f',
      },
      background: linear(155, '#f7f8ef', '#dfe9d4'),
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
      en: 'Icy blue gradients, snow-white cards and silver-blue details without distracting animation.',
      ro: 'Gradienți albastru înghețat, carduri alb de zăpadă și detalii argintii fără animații deranjante.',
    },
    tags: ['winter', 'snow', 'ice', 'blue', 'holiday'],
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
      background: linear(160, '#f2f9fd', '#bdd4e6'),
      headingFont: 'serif-modern',
      bodyFont: 'system-sans',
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
      divider: { type: 'dots', surface: 'card' },
    }),
  },
  {
    id: 'cozy-cabin',
    name: 'Cozy Cabin',
    category: 'seasonal',
    era: 'Winter holidays',
    description: {
      en: 'Warm cocoa, cream and terracotta with sturdy serif type for a fireside holiday mood.',
      ro: 'Cacao caldă, crem și teracotă, cu font serif solid pentru o atmosferă de sărbători la cămin.',
    },
    tags: ['cozy', 'cabin', 'christmas', 'terracotta', 'warm'],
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
      background: linear(150, '#f8eddd', '#dfc39e'),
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
      en: 'Midnight navy and celebratory gold with elegant type and static confetti-like dot dividers.',
      ro: 'Bleumarin de miezul nopții și auriu festiv, cu tipografie elegantă și separatoare punctate statice.',
    },
    tags: ['new year', 'party', 'midnight', 'gold', 'celebration'],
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
      background: radial('#222849', '#090b18'),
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

/** Compact, exact component vocabulary used in model prompts and template previews. */
export function describeComposition(recipe: StyleComposition): string {
  const divider = recipe.divider ? `${recipe.divider.type}/${recipe.divider.surface}` : 'none';
  return [
    `layout=${recipe.layout}`,
    `header=${recipe.headerSurface}/${recipe.headerAlign}`,
    `about=${recipe.aboutSurface}`,
    `content=${recipe.contentSurface}`,
    `sections=${recipe.sectionVariant}/${recipe.sectionsColumns}`,
    `lists=${recipe.listPresentation}`,
    `facts=${recipe.factsPresentation}`,
    `links=${recipe.linksPresentation}`,
    `divider=${divider}`,
    `avatar=${recipe.avatar}`,
  ].join('; ');
}

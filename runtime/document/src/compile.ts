import { ContractError } from '../../contracts/src/diagnostics.js';
import { LIMITS, VERSIONS } from '../../contracts/src/policy.js';
import type { ProfileNodeV2, ProfileTreeV2 } from '../../contracts/src/schemas.js';
import type { ProfileDocument, Theme } from './schema.js';
import {
  FONT_STACKS,
  LETTER_SPACING_TOKENS,
  SCALE_TOKENS,
  SHADOW_TOKENS,
  SPACING_TOKENS,
} from './catalog.js';
import type { ProfileComponent } from './schema.js';

export interface CompiledProfile {
  tree: ProfileTreeV2;
  css: string;
}

type ElementNodeV2 = Extract<ProfileNodeV2, { kind: 'element' }>;
const element = (
  tag: ElementNodeV2['tag'],
  className: string,
  children: ProfileNodeV2[] = [],
  extra: Partial<ElementNodeV2['props']> = {},
): ElementNodeV2 => ({
  kind: 'element',
  tag,
  props: { ...(className ? { className } : {}), ...extra },
  children,
});

const data = (field: 'displayName' | 'tagline' | 'mood' | 'bio'): ProfileNodeV2 => ({
  kind: 'data',
  field,
});

const classes = (...values: (string | undefined | false)[]): string =>
  values.filter((value): value is string => Boolean(value)).join(' ');

function styleClasses(component: ProfileComponent): string {
  const style = component.style ?? {};
  return classes(
    style.surface && style.surface !== 'plain' ? 'os-surface-' + style.surface : undefined,
    style.align === 'center'
      ? 'os-align-center'
      : style.align === 'end'
        ? 'os-align-end'
        : undefined,
    style.width ? 'os-width-' + style.width : undefined,
  );
}

function componentClasses(component: ProfileComponent): string {
  return classes(
    'os-component',
    'os-' + component.type,
    'os-c-' + component.id,
    styleClasses(component),
  );
}

/** Wraps a content-binding node so a component keeps its own classes without fabricating markup. */
const binding = (component: ProfileComponent, node: ProfileNodeV2): ProfileNodeV2 =>
  element('div', componentClasses(component), [node]);

function renderComponent(component: ProfileComponent): ProfileNodeV2 {
  switch (component.type) {
    case 'header': {
      const text: ProfileNodeV2[] = [element('h1', '', [data('displayName')])];
      if (component.showTagline) text.push(element('p', 'os-tagline', [data('tagline')]));
      if (component.showMood) {
        text.push(
          element('p', 'os-mood', [
            element('span', 'os-mood-label', [{ kind: 'text', value: 'Mood: ' }]),
            data('mood'),
          ]),
        );
      }
      const textGroup = element('div', 'os-header-text', text, { dir: 'auto' });
      const children: ProfileNodeV2[] =
        component.avatar === 'none'
          ? [textGroup]
          : [{ kind: 'avatar', shape: component.avatar }, textGroup];
      return element('header', componentClasses(component), children);
    }
    case 'about': {
      const children: ProfileNodeV2[] = [];
      if (component.heading)
        children.push(element('h2', '', [{ kind: 'text', value: component.heading }]));
      children.push(element('p', '', [data('bio')]));
      return element('section', componentClasses(component), children);
    }
    case 'section':
      return binding(component, {
        kind: 'section',
        ref: component.contentId,
        variant: component.variant,
      });
    case 'sections':
      return element(
        'div',
        classes(
          componentClasses(component),
          'os-sections',
          'os-columns-' + component.columns,
          'os-variant-' + component.variant,
        ),
        [{ kind: 'sections' }],
      );
    case 'list':
      return binding(component, {
        kind: 'list',
        ref: component.contentId,
        presentation: component.presentation,
      });
    case 'facts':
      return binding(component, {
        kind: 'facts',
        ref: component.contentId,
        presentation: component.presentation,
      });
    case 'links': {
      const children: ProfileNodeV2[] = [];
      if (component.heading)
        children.push(element('h2', '', [{ kind: 'text', value: component.heading }]));
      children.push({ kind: 'links', presentation: component.presentation });
      return element('section', componentClasses(component), children);
    }
    case 'divider':
      switch (component.divider) {
        case 'line':
          return element('hr', classes(componentClasses(component), 'os-divider-line'));
        case 'space':
          return element('div', classes(componentClasses(component), 'os-divider-space'), []);
        case 'dots':
          return element('div', classes(componentClasses(component), 'os-divider-dots'), [
            element('span', ''),
            element('span', ''),
            element('span', ''),
          ]);
      }
  }
}

const transparent = '#00000000';

/** Tiled background sizes in pixels; every pattern stays a handful of layered gradients. */
const PATTERN_TILES = {
  checker: { small: 20, medium: 32, large: 48 },
  stars: { small: 28, medium: 44, large: 64 },
  pinstripe: { small: 10, medium: 18, large: 28 },
  grid: { small: 16, medium: 26, large: 40 },
  dots: { small: 14, medium: 22, large: 32 },
  gingham: { small: 18, medium: 30, large: 44 },
  diagonal: { small: 14, medium: 24, large: 36 },
} as const;

function rgbaOf(hex: string, alpha: string): string {
  const value = Number.parseInt(hex.slice(1), 16);
  return (
    'rgba(' +
    String(value >> 16) +
    ',' +
    String((value >> 8) & 255) +
    ',' +
    String(value & 255) +
    ',' +
    alpha +
    ')'
  );
}

const tileLayer = (gradient: string, x: number, y: number, tile: number): string =>
  `${gradient} ${String(x)}px ${String(y)}px/${String(tile)}px ${String(tile)}px`;

export const backgroundValue = (background: Theme['background'], fallback: string): string => {
  switch (background.kind) {
    case 'solid':
      return fallback;
    case 'linear':
      return (
        'linear-gradient(' +
        String(background.angle) +
        'deg, ' +
        background.stops.map((stop) => stop.color + ' ' + String(stop.at) + '%').join(', ') +
        ')'
      );
    case 'radial':
      return (
        'radial-gradient(circle at 50% 0%, ' +
        background.stops.map((stop) => stop.color + ' ' + String(stop.at) + '%').join(', ') +
        ')'
      );
    case 'pattern': {
      const tile = PATTERN_TILES[background.pattern][background.scale];
      const ink = background.ink;
      const tiles = (...layers: string[]): string => [...layers, fallback].join(',');
      switch (background.pattern) {
        case 'checker': {
          const square = `linear-gradient(45deg,${ink} 25%,${transparent} 25% 75%,${ink} 75%)`;
          return tiles(tileLayer(square, 0, 0, tile), tileLayer(square, tile / 2, tile / 2, tile));
        }
        case 'stars': {
          const vertical = `radial-gradient(ellipse 1.6px 5.5px at 50% 50%,${ink} 0 60%,${transparent} 62%)`;
          const horizontal = `radial-gradient(ellipse 5.5px 1.6px at 50% 50%,${ink} 0 60%,${transparent} 62%)`;
          return tiles(tileLayer(vertical, 0, 0, tile), tileLayer(horizontal, 0, 0, tile));
        }
        case 'pinstripe':
          return tiles(
            tileLayer(`linear-gradient(90deg,${ink} 0 2px,${transparent} 2px)`, 0, 0, tile),
          );
        case 'grid':
          return tiles(
            tileLayer(`linear-gradient(90deg,${ink} 0 1px,${transparent} 1px)`, 0, 0, tile),
            tileLayer(`linear-gradient(${ink} 0 1px,${transparent} 1px)`, 0, 0, tile),
          );
        case 'dots':
          return tiles(
            tileLayer(`radial-gradient(circle,${ink} 0 18%,${transparent} 18%)`, 0, 0, tile),
          );
        case 'gingham': {
          const stripe = `linear-gradient(90deg,${rgbaOf(ink, '0.45')} 0 50%,${transparent} 50%)`;
          const across = `linear-gradient(${rgbaOf(ink, '0.45')} 0 50%,${transparent} 50%)`;
          return tiles(tileLayer(stripe, 0, 0, tile), tileLayer(across, 0, 0, tile));
        }
        case 'diagonal':
          return tiles(
            tileLayer(
              `linear-gradient(45deg,${ink} 25%,${transparent} 25% 50%,${ink} 50% 75%,${transparent} 75%)`,
              0,
              0,
              tile,
            ),
          );
      }
    }
  }
};

function themeCss(theme: Theme): string {
  const { palette, shape, typography } = theme;
  const space = SPACING_TOKENS[theme.spacing];
  const scale = SCALE_TOKENS[typography.scale];
  const radius = String(shape.radius) + 'px';
  const border =
    shape.borderWidth === 0
      ? 'none'
      : String(shape.borderWidth) + 'px ' + shape.borderStyle + ' ' + palette.border;
  const cardShadow = theme.shadow === 'none' ? 'none' : SHADOW_TOKENS[theme.shadow];
  const hoverRule =
    theme.hover === 'none'
      ? ''
      : theme.hover === 'lift'
        ? '.os-hover-lift .os-surface-card:hover { box-shadow: ' +
          SHADOW_TOKENS.strong +
          '; } .os-hover-lift .os-component:hover { box-shadow: ' +
          SHADOW_TOKENS.strong +
          '; }'
        : '.os-hover-accent .os-surface-card:hover { border-color: ' +
          palette.accent +
          '; } .os-hover-accent .os-component:hover { border-color: ' +
          palette.accent +
          '; }';
  return [
    'html, body { margin: 0; min-height: 100vh; background: ' +
      backgroundValue(theme.background, palette.background) +
      '; }',
    '.os-profile { margin: 0 auto; max-width: 56rem; padding: ' +
      space.padding +
      '; background: ' +
      backgroundValue(theme.background, palette.background) +
      '; color: ' +
      palette.text +
      '; font-family: ' +
      FONT_STACKS[typography.bodyFont] +
      '; font-size: ' +
      scale.base +
      '; line-height: ' +
      scale.line +
      '; letter-spacing: ' +
      LETTER_SPACING_TOKENS[typography.letterSpacing] +
      '; overflow-wrap: anywhere; }',
    '.os-profile h1 { margin: 0 0 0.35em; font-family: ' +
      FONT_STACKS[typography.headingFont] +
      '; font-size: ' +
      scale.heading +
      '; font-weight: ' +
      String(typography.headingWeight) +
      '; line-height: 1.15; text-transform: ' +
      (typography.headingCase === 'uppercase' ? 'uppercase' : 'none') +
      '; }',
    '.os-profile h2 { margin: 0 0 0.5em; font-family: ' +
      FONT_STACKS[typography.headingFont] +
      '; font-size: 1.35em; font-weight: ' +
      String(typography.headingWeight) +
      '; line-height: 1.25; text-transform: ' +
      (typography.headingCase === 'uppercase' ? 'uppercase' : 'none') +
      '; }',
    '.os-profile p { margin: 0 0 0.75em; }',
    '.os-regions { display: grid; gap: ' + space.gap + '; }',
    '.os-layout-single .os-regions { grid-template-columns: minmax(0, 1fr); }',
    '.os-layout-two-column .os-regions, .os-layout-sidebar-left .os-regions, .os-layout-sidebar-right .os-regions { grid-template-columns: repeat(auto-fit, minmax(min(100%, 18rem), 1fr)); }',
    '.os-layout-sidebar-left .os-region-main { grid-column: 2; }',
    '.os-layout-sidebar-left .os-region-aside { grid-column: 1; }',
    '.os-layout-sidebar-right .os-region-aside { grid-column: 2; }',
    '.os-region-main, .os-region-aside { display: grid; gap: ' + space.gap + '; }',
    '.os-component, .os-header, .os-about, .os-section, .os-list, .os-facts, .os-links { margin: 0; }',
    '.os-surface-card { background: ' +
      palette.surface +
      '; border: ' +
      border +
      '; border-radius: ' +
      radius +
      '; padding: ' +
      space.block +
      '; box-shadow: ' +
      cardShadow +
      '; }',
    '.os-surface-outlined { border: ' +
      border +
      '; border-radius: ' +
      radius +
      '; padding: ' +
      space.block +
      '; }',
    '.os-surface-accent { background: ' +
      palette.accent +
      '; color: ' +
      palette.accentText +
      '; border-radius: ' +
      radius +
      '; padding: ' +
      space.block +
      '; }',
    '.os-surface-accent h2, .os-surface-accent h1, .os-surface-accent .os-tagline, .os-surface-accent .os-mood { color: ' +
      palette.accentText +
      '; }',
    '.os-align-center { text-align: center; }',
    '.os-align-end { text-align: end; }',
    '.os-width-narrow { max-width: 32rem; margin-left: auto; margin-right: auto; }',
    '.os-width-wide { max-width: 100%; }',
    '.os-header { display: flex; align-items: center; justify-content: flex-start; gap: 1.25rem; flex-wrap: wrap; }',
    '.os-header-text { display: flex; flex-direction: column; align-items: flex-start; text-align: start; min-width: 0; max-width: 38rem; }',
    '.os-header-text h1 { margin-bottom: 0.28em; overflow-wrap: anywhere; }',
    '.os-header.os-align-center { justify-content: center; }',
    '.os-header.os-align-center .os-header-text { align-items: center; text-align: center; }',
    '.os-header.os-align-end { flex-direction: row-reverse; justify-content: flex-start; }',
    '.os-header.os-align-end .os-header-text { align-items: flex-end; text-align: end; }',
    '.os-tagline, .os-mood { color: ' + palette.mutedText + '; }',
    '.os-mood { font-size: 0.95em; }',
    '.os-avatar { display: block; width: 84px; min-width: 84px; height: 84px; margin: 0; object-fit: cover; border: 1px solid ' +
      palette.border +
      '; background: ' +
      palette.surface +
      '; }',
    '.os-avatar-circle { border-radius: 50%; }',
    '.os-avatar-rounded { border-radius: 16px; }',
    '.os-avatar-square { border-radius: 0; }',
    '.os-sections { display: grid; gap: ' + space.gap + '; }',
    '.os-columns-auto { grid-template-columns: repeat(auto-fit, minmax(min(100%, 16rem), 1fr)); }',
    '.os-variant-quote .os-section p { border: 3px solid ' +
      palette.accent +
      '; padding: 0.75em 1em; color: ' +
      palette.mutedText +
      '; }',
    '.os-variant-highlight { background: ' +
      palette.surface +
      '; border: 4px solid ' +
      palette.accent +
      '; padding: ' +
      space.block +
      '; border-radius: ' +
      radius +
      '; }',
    '.os-list ul { margin: 0; padding-left: 1.25em; }',
    '.os-list ol { margin: 0; padding-left: 1.5em; }',
    '.os-list-chips ul { display: flex; flex-wrap: wrap; gap: 0.5em; margin: 0; padding: 0; list-style-type: none; }',
    '.os-list-chips li { background: ' +
      palette.surface +
      '; border: 1px solid ' +
      palette.border +
      '; border-radius: 999px; padding: 0.25em 0.75em; }',
    '.os-facts-rows { display: grid; gap: 0.5em; }',
    '.os-facts-grid { display: grid; gap: 0.75em; grid-template-columns: repeat(auto-fit, minmax(min(100%, 10rem), 1fr)); }',
    '.os-facts-grid div, .os-facts-rows div { display: grid; gap: 0.15em; }',
    '.os-facts strong { color: ' + palette.mutedText + '; font-weight: 600; }',
    '.os-facts dt, .os-facts dd { margin: 0; }',
    '.os-links ul { display: grid; gap: 0.5em; margin: 0; padding: 0; list-style-type: none; }',
    '.os-links-buttons ul { display: flex; flex-wrap: wrap; gap: 0.5em; }',
    '.os-links a { color: ' + palette.accent + '; text-decoration: underline; }',
    '.os-links-buttons a { background: ' +
      palette.surface +
      '; border: 1px solid ' +
      palette.border +
      '; border-radius: 999px; padding: 0.35em 0.8em; text-decoration: none; }',
    '.os-links a:focus-visible { box-shadow: 0 0 0 3px ' + palette.accent + '; }',
    '.os-divider-line { height: 1px; border: 0; background: ' + palette.border + '; }',
    '.os-divider-space { height: ' + space.block + '; }',
    '.os-divider-dots { display: flex; justify-content: center; gap: 0.5em; }',
    '.os-divider-dots span { width: 6px; height: 6px; border-radius: 50%; background: ' +
      palette.accent +
      '; }',
    // Divider type and surface are independent: a line can be a flat rule or a short card/outlined/accent band.
    '.os-divider-line.os-surface-card { height: 8px; padding: 0; background: ' +
      palette.surface +
      '; border: ' +
      border +
      '; }',
    '.os-divider-line.os-surface-outlined { height: 8px; padding: 0; background: rgba(0, 0, 0, 0); border: ' +
      border +
      '; }',
    '.os-divider-line.os-surface-accent { height: 8px; padding: 0; background: ' +
      palette.accent +
      '; border: 0; }',
    '.os-divider-space.os-surface-card, .os-divider-space.os-surface-outlined, .os-divider-space.os-surface-accent { padding: 0; }',
    '.os-divider-dots.os-surface-accent span { background: ' + palette.accentText + '; }',
    '.os-component:focus-visible { box-shadow: 0 0 0 3px ' + palette.accent + '; }',
    ...(hoverRule ? [hoverRule] : []),
  ].join('\n');
}

/**
 * profile-compiler-v1: a pure, deterministic document → tree + CSS transform.
 * Content is not an input; the trusted renderer binds it from profile-data-v2 at artifact assembly.
 */
export function compileDocument(document: ProfileDocument): CompiledProfile {
  const main = document.layout.regions.main.map(renderComponent);
  const aside = (document.layout.regions.aside ?? []).map(renderComponent);
  if (!document.layout.regions.main.some((component) => component.type === 'header')) {
    main.unshift(
      element('header', 'os-component os-header os-fallback-header', [
        element('h1', '', [data('displayName')]),
      ]),
    );
  }
  const regions: ProfileNodeV2[] = [
    element('div', 'os-region-main', main),
    ...(aside.length ? [element('div', 'os-region-aside', aside)] : []),
  ];
  const theme = document.theme;
  const root = element(
    'main',
    classes(
      'os-profile',
      'os-layout-' + document.layout.kind,
      'os-space-' + theme.spacing,
      'os-scale-' + theme.typography.scale,
      'os-shadow-' + theme.shadow,
      'os-hover-' + theme.hover,
    ),
    [element('div', 'os-regions', regions)],
  );
  const tree: ProfileTreeV2 = { schemaVersion: VERSIONS.treeV2, root };
  const css = themeCss(theme);
  // Fail before emitting anything the validator would reject on size grounds.
  let nodes = 0;
  const stack: ProfileNodeV2[] = [root];
  while (stack.length) {
    const node = stack.pop();
    if (node?.kind === 'element') stack.push(...node.children);
    if (++nodes > LIMITS.nodes)
      throw new ContractError('TREE_COMPLEXITY', 'Tree exceeds limits', '$');
  }
  if (new TextEncoder().encode(css).length > LIMITS.cssBytes)
    throw new ContractError('SIZE_LIMIT', 'CSS exceeds byte limit', 'styles.css');
  if ((css.match(/\{/g) ?? []).length > LIMITS.cssRules)
    throw new ContractError('CSS_SELECTOR', 'Too many CSS rules', 'styles.css');
  return { tree, css };
}

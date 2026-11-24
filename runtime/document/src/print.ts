import { VERSIONS } from '../../contracts/src/policy.js';
import type { ProfileNodeV2, ProfileTreeV2 } from '../../contracts/src/schemas.js';

const ATTRIBUTE_ORDER = ['className', 'id', 'title', 'role', 'aria-label', 'dir'] as const;
const VOID_TAGS = new Set(['br', 'hr']);

const attribute = (value: string): string =>
  value
    .replaceAll('&', '&amp;')
    .replaceAll('"', '&quot;')
    .replaceAll('<', '&lt;')
    .replaceAll('>', '&gt;');

/** A JS string literal that is safe to embed in JSX as an expression container. */
const textExpression = (value: string): string =>
  '{' + JSON.stringify(value).replaceAll('\u2028', '\\u2028').replaceAll('\u2029', '\\u2029') + '}';

function printNode(node: ProfileNodeV2): string {
  switch (node.kind) {
    case 'text':
      return textExpression(node.value);
    case 'data':
      return '{data.' + node.field + '}';
    case 'sections':
      return '<Sections />';
    case 'section':
      return '<Section id="' + attribute(node.ref) + '" variant="' + node.variant + '" />';
    case 'list':
      return '<List id="' + attribute(node.ref) + '" presentation="' + node.presentation + '" />';
    case 'facts':
      return '<Facts id="' + attribute(node.ref) + '" presentation="' + node.presentation + '" />';
    case 'links':
      return '<Links presentation="' + node.presentation + '" />';
    case 'avatar':
      return '<Avatar shape="' + node.shape + '" />';
    case 'element': {
      const props = ATTRIBUTE_ORDER.flatMap((name) => {
        const value = node.props[name];
        return value === undefined ? [] : [' ' + name + '="' + attribute(value) + '"'];
      }).join('');
      const children = node.children.map(printNode).join('');
      if (VOID_TAGS.has(node.tag)) return '<' + node.tag + props + ' />';
      return '<' + node.tag + props + '>' + children + '</' + node.tag + '>';
    }
  }
}

export function printJsx(tree: ProfileTreeV2): string {
  return 'export default function Profile({ data }) { return ' + printNode(tree.root) + '; }';
}

export interface EjectedSource {
  manifest: {
    schemaVersion: typeof VERSIONS.sourceV2;
    runtimeVersion: typeof VERSIONS.runtimeV2;
    policyVersion: typeof VERSIONS.policyV2;
    entryPoint: 'Profile.tsx';
    authoring: 'code';
  };
  files: { 'Profile.tsx': string; 'styles.css': string };
}

/** profile-source-v2 code bundle for the one-way eject. */
export function printSource(tree: ProfileTreeV2, css: string): EjectedSource {
  return {
    manifest: {
      schemaVersion: VERSIONS.sourceV2,
      runtimeVersion: VERSIONS.runtimeV2,
      policyVersion: VERSIONS.policyV2,
      entryPoint: 'Profile.tsx',
      authoring: 'code',
    },
    files: { 'Profile.tsx': printJsx(tree), 'styles.css': css },
  };
}

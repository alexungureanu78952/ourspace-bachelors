import postcss from 'postcss';
import selectorParser from 'postcss-selector-parser';
import valueParser from 'postcss-value-parser';
import { fail } from '../../contracts/src/diagnostics.js';
import {
  CSS_FUNCTIONS,
  CSS_FUNCTIONS_V2,
  CSS_PROPERTIES,
  CSS_PROPERTIES_V2,
  CSS_PSEUDO_CLASSES,
  LIMITS,
} from '../../contracts/src/policy.js';
import { utf8Bytes } from './contracts.js';
export function validateCss(css: string): string {
  if (utf8Bytes(css) > LIMITS.cssBytes) fail('SIZE_LIMIT', 'CSS exceeds byte limit', 'styles.css');
  if (/[<>\\\\]/.test(css))
    fail('CSS_ENCODING', 'HTML delimiters and CSS escapes are unsupported', 'styles.css');
  let root: postcss.Root;
  try {
    root = postcss.parse(css);
  } catch {
    fail('CSS_SYNTAX', 'Malformed CSS', 'styles.css');
  }
  let rules = 0,
    declarations = 0;
  root.walk((node) => {
    if (node.type === 'comment') return;
    if (node.type === 'rule') {
      if (
        node.parent?.type !== 'root' ||
        ++rules > LIMITS.cssRules ||
        node.selector.length > LIMITS.selectorChars ||
        !/^[a-zA-Z0-9.# ,+~-]+$/.test(node.selector)
      )
        fail('CSS_SELECTOR', 'Unsupported selector', 'styles.css');
      return;
    }
    if (
      node.type !== 'decl' ||
      node.parent?.type !== 'rule' ||
      ++declarations > LIMITS.cssDeclarations ||
      !CSS_PROPERTIES.includes(node.prop) ||
      node.important ||
      node.value.length > LIMITS.valueChars
    )
      fail('CSS_POLICY', 'Unsupported CSS construct', 'styles.css');
    valueParser(node.value).walk((value) => {
      if (
        value.type === 'function' &&
        !CSS_FUNCTIONS.some((fn) => fn === value.value.toLowerCase())
      )
        fail('CSS_FUNCTION', 'Unsupported CSS function', 'styles.css');
      if (value.type === 'word' && /url|expression|javascript|https?:|data:/i.test(value.value))
        fail('CSS_VALUE', 'Unsupported CSS value', 'styles.css');
    });
  });
  return root.toString();
}

const GRADIENT_FUNCTIONS = new Set(['linear-gradient', 'radial-gradient']);
const GRADIENT_WORDS = new Set(['to', 'top', 'right', 'bottom', 'left', 'at', 'circle', 'ellipse']);
// Hex colors, numbers, percentages and lengths are "word" tokens; bare identifiers are not allowed.
const isGradientWord = (value: string): boolean =>
  GRADIENT_WORDS.has(value.toLowerCase()) ||
  /^#(?:[0-9a-f]{3,4}|[0-9a-f]{6}|[0-9a-f]{8})$/i.test(value) ||
  /^[+-]?(?:\d*\.)?\d+(?:%|deg|rad|turn|grad|px|rem|em|ch|ex|vw|vh|vmin|vmax|fr)?$/i.test(value);

function validateSelectorV2(selector: string): void {
  if (utf8Bytes(selector) > LIMITS.selectorChars)
    fail('CSS_SELECTOR', 'Selector exceeds its length limit', 'styles.css');
  if (selector.includes('\\'))
    fail('CSS_ENCODING', 'CSS escapes are unsupported in selectors', 'styles.css');
  let root: selectorParser.Root;
  try {
    root = selectorParser().astSync(selector);
  } catch {
    fail('CSS_SELECTOR', 'Malformed selector', 'styles.css');
  }
  if (root.nodes.length === 0) fail('CSS_SELECTOR', 'Empty selector', 'styles.css');
  for (const rule of root.nodes) {
    const compounds = rule.nodes;
    let pseudoInCompound = 0;
    for (const [index, node] of compounds.entries()) {
      if (node.type === 'combinator') {
        if (![' ', '~', '+'].includes(node.value))
          fail('CSS_SELECTOR', 'Unsupported combinator', 'styles.css');
        pseudoInCompound = 0;
        continue;
      }
      if (node.type === 'pseudo') {
        const name = node.value.replace(/^:/, '').toLowerCase();
        if (
          node.value.startsWith('::') ||
          node.nodes.length > 0 ||
          !CSS_PSEUDO_CLASSES.some((pseudo) => pseudo === name) ||
          ++pseudoInCompound > 1
        )
          fail('CSS_SELECTOR', 'Unsupported pseudo-class', 'styles.css');
        const next = compounds[index + 1];
        if (next && next.type !== 'combinator')
          fail('CSS_SELECTOR', 'Pseudo-classes must end a compound selector', 'styles.css');
        continue;
      }
      if (!['tag', 'class', 'id'].includes(node.type))
        fail('CSS_SELECTOR', 'Unsupported selector construct', 'styles.css');
    }
  }
}

function validateValueV2(value: string): void {
  if (utf8Bytes(value) > LIMITS.valueChars)
    fail('CSS_POLICY', 'Declaration value exceeds its limit', 'styles.css');
  valueParser(value).walk((node) => {
    if (node.type === 'function') {
      const name = node.value.toLowerCase();
      if (!CSS_FUNCTIONS_V2.some((fn) => fn === name))
        fail('CSS_FUNCTION', 'Unsupported CSS function', 'styles.css');
      if (GRADIENT_FUNCTIONS.has(name))
        for (const child of node.nodes)
          if (child.type === 'word' && !isGradientWord(child.value))
            fail('CSS_VALUE', 'Gradient arguments must be colors, angles or stops', 'styles.css');
      return;
    }
    if (node.type === 'word' && isUnsafeWord(node.value))
      fail('CSS_VALUE', 'Unsupported CSS value', 'styles.css');
  });
}

const isUnsafeWord = (value: string): boolean =>
  /url|expression|javascript|https?:|data:|var/i.test(value);

/** profile-policy-v2 (PROFILE_DOCUMENT_SPEC.md section 8.3): policy v1 plus bounded selectors and functions. */
export function validateCssV2(css: string): string {
  if (utf8Bytes(css) > LIMITS.cssBytes) fail('SIZE_LIMIT', 'CSS exceeds byte limit', 'styles.css');
  if (/[<>\\]/.test(css))
    fail('CSS_ENCODING', 'HTML delimiters and CSS escapes are unsupported', 'styles.css');
  let root: postcss.Root;
  try {
    root = postcss.parse(css);
  } catch {
    fail('CSS_SYNTAX', 'Malformed CSS', 'styles.css');
  }
  let rules = 0;
  let declarations = 0;
  root.walk((node) => {
    if (node.type === 'comment') return;
    if (node.type === 'atrule') fail('CSS_ATRULE', 'At-rules are unsupported', 'styles.css');
    if (node.type === 'rule') {
      if (node.parent?.type !== 'root' || ++rules > LIMITS.cssRules)
        fail('CSS_SELECTOR', 'Unsupported selector', 'styles.css');
      validateSelectorV2(node.selector);
      return;
    }
    if (
      node.type !== 'decl' ||
      node.parent?.type !== 'rule' ||
      ++declarations > LIMITS.cssDeclarations ||
      !(CSS_PROPERTIES_V2 as readonly string[]).includes(node.prop) ||
      node.prop.startsWith('--') ||
      node.important
    )
      fail('CSS_POLICY', 'Unsupported CSS construct', 'styles.css');
    validateValueV2(node.value);
  });
  return root.toString();
}

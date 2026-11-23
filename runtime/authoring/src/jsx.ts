import ts from 'typescript';
import { decodeHTMLStrict } from 'entities';
import { fail } from '../../contracts/src/diagnostics.js';
import {
  ATTRIBUTES,
  DATA_FIELDS,
  DATA_FIELDS_V2,
  LIMITS,
  TAGS,
  VERSIONS,
} from '../../contracts/src/policy.js';
import type {
  ProfileNode,
  ProfileNodeV2,
  ProfileTree,
  ProfileTreeV2,
} from '../../contracts/src/schemas.js';
import { propsSchema } from '../../contracts/src/schemas.js';

type AnyNode = ProfileNode | ProfileNodeV2;
type BindingBuilder = (props: Record<string, string>) => ProfileNodeV2;
interface Binding {
  props: readonly string[];
  build: BindingBuilder;
}

interface Dialect {
  dataFields: readonly string[];
  bindings: Record<string, Binding>;
  filterWhitespaceText: boolean;
  /** Adds content-binding components that only source-v2 and tree-v2 understand. */
  version: typeof VERSIONS.tree | typeof VERSIONS.treeV2;
}

const componentId = /^[a-z0-9-]{1,40}$/;
const requireId = (props: Record<string, string>, source: string): string => {
  const id = props['id'];
  if (!id || !componentId.test(id))
    fail('SOURCE_COMPONENT', 'Binding components need a valid content id', source);
  return id;
};

export const SOURCE_V2_BINDINGS: Record<string, Binding> = {
  Section: {
    props: ['id', 'variant'],
    build: (props) => {
      const variant = props['variant'];
      if (!['plain', 'quote', 'highlight'].includes(variant ?? ''))
        fail('SOURCE_COMPONENT', 'Unsupported section variant', 'Profile.tsx');
      return {
        kind: 'section',
        ref: requireId(props, 'Profile.tsx'),
        variant: variant as 'plain' | 'quote' | 'highlight',
      };
    },
  },
  List: {
    props: ['id', 'presentation'],
    build: (props) => {
      const presentation = props['presentation'];
      if (!['bullets', 'numbered', 'chips'].includes(presentation ?? ''))
        fail('SOURCE_COMPONENT', 'Unsupported list presentation', 'Profile.tsx');
      return {
        kind: 'list',
        ref: requireId(props, 'Profile.tsx'),
        presentation: presentation as 'bullets' | 'numbered' | 'chips',
      };
    },
  },
  Facts: {
    props: ['id', 'presentation'],
    build: (props) => {
      const presentation = props['presentation'];
      if (!['rows', 'grid'].includes(presentation ?? ''))
        fail('SOURCE_COMPONENT', 'Unsupported facts presentation', 'Profile.tsx');
      return {
        kind: 'facts',
        ref: requireId(props, 'Profile.tsx'),
        presentation: presentation as 'rows' | 'grid',
      };
    },
  },
  Links: {
    props: ['presentation'],
    build: (props) => {
      const presentation = props['presentation'];
      if (!['buttons', 'list'].includes(presentation ?? ''))
        fail('SOURCE_COMPONENT', 'Unsupported links presentation', 'Profile.tsx');
      return { kind: 'links', presentation: presentation as 'buttons' | 'list' };
    },
  },
  Avatar: {
    props: ['shape'],
    build: (props) => {
      const shape = props['shape'];
      if (!['circle', 'rounded', 'square'].includes(shape ?? ''))
        fail('SOURCE_COMPONENT', 'Unsupported avatar shape', 'Profile.tsx');
      return { kind: 'avatar', shape: shape as 'circle' | 'rounded' | 'square' };
    },
  },
  Sections: { props: [], build: () => ({ kind: 'sections' }) },
};

const v1: Dialect = {
  dataFields: DATA_FIELDS,
  bindings: {},
  filterWhitespaceText: true,
  version: VERSIONS.tree,
};
const v2: Dialect = {
  dataFields: DATA_FIELDS_V2,
  bindings: SOURCE_V2_BINDINGS,
  filterWhitespaceText: false,
  version: VERSIONS.treeV2,
};

interface Parsed {
  root: AnyNode;
}

function parse(source: string, dialect: Dialect): Parsed {
  if (Buffer.byteLength(source, 'utf8') > LIMITS.sourceBytes)
    fail('SIZE_LIMIT', 'Source exceeds byte limit', 'Profile.tsx');
  let file: ts.SourceFile;
  try {
    file = ts.createSourceFile(
      'Profile.tsx',
      source,
      ts.ScriptTarget.Latest,
      true,
      ts.ScriptKind.TSX,
    );
  } catch {
    fail('SOURCE_SYNTAX', 'Unable to parse source within parser limits', 'Profile.tsx');
  }
  // TypeScript 6 parser diagnostics are exposed at runtime but omitted from SourceFile's public type.
  const diagnostics = (file as ts.SourceFile & { parseDiagnostics: readonly ts.Diagnostic[] })
    .parseDiagnostics;
  if (diagnostics.length) fail('SOURCE_SYNTAX', 'Malformed TSX', 'Profile.tsx');
  const reject = (code: string, message: string, node: ts.Node): never => {
    const location = file.getLineAndCharacterOfPosition(node.getStart(file));
    return fail(
      code,
      message,
      'Profile.tsx:' + String(location.line + 1) + ':' + String(location.character + 1),
    );
  };
  const fn = file.statements[0];
  if (file.statements.length !== 1 || !fn || !ts.isFunctionDeclaration(fn))
    fail('SOURCE_MODULE', 'Only a default Profile function is supported', 'Profile.tsx');
  if (
    fn.name?.text !== 'Profile' ||
    fn.asteriskToken ||
    fn.typeParameters ||
    fn.type ||
    fn.modifiers?.length !== 2 ||
    fn.modifiers[0]?.kind !== ts.SyntaxKind.ExportKeyword ||
    fn.modifiers[1]?.kind !== ts.SyntaxKind.DefaultKeyword
  )
    reject('SOURCE_MODULE', 'Expected export default function Profile', fn);
  const parameter = fn.parameters[0];
  if (
    fn.parameters.length !== 1 ||
    !parameter ||
    parameter.type ||
    parameter.initializer ||
    parameter.questionToken ||
    parameter.dotDotDotToken ||
    parameter.modifiers ||
    !ts.isObjectBindingPattern(parameter.name) ||
    parameter.name.elements.length !== 1
  )
    return reject('SOURCE_PARAMETER', 'Expected { data } parameter', fn);
  const binding = parameter.name.elements[0];
  if (
    !binding ||
    !ts.isIdentifier(binding.name) ||
    binding.name.text !== 'data' ||
    binding.propertyName ||
    binding.initializer ||
    binding.dotDotDotToken
  )
    reject('SOURCE_PARAMETER', 'Expected { data } parameter', parameter);
  const statement = fn.body?.statements[0];
  if (
    fn.body?.statements.length !== 1 ||
    !statement ||
    !ts.isReturnStatement(statement) ||
    !statement.expression
  )
    return reject('SOURCE_EXECUTION', 'Only a JSX return is allowed', fn);
  let expression = statement.expression;
  while (ts.isParenthesizedExpression(expression)) expression = expression.expression;
  let count = 0;
  function visit(node: ts.Node, depth = 0): AnyNode {
    if (++count > LIMITS.nodes || depth > LIMITS.depth)
      reject('TREE_COMPLEXITY', 'Tree exceeds limits', node);
    if (ts.isJsxText(node))
      return { kind: 'text', value: decodeHTMLStrict(node.text.replace(/\s+/g, ' ')) };
    if (ts.isJsxExpression(node)) {
      const e = node.expression;
      if (dialect.version === VERSIONS.treeV2 && e && ts.isStringLiteral(e))
        return { kind: 'text', value: e.text };
      if (
        !node.dotDotDotToken &&
        e &&
        ts.isPropertyAccessExpression(e) &&
        !e.questionDotToken &&
        ts.isIdentifier(e.expression) &&
        e.expression.text === 'data'
      ) {
        if (e.name.text === 'sections') return { kind: 'sections' };
        const field = dialect.dataFields.find((field) => field === e.name.text);
        if (field) return { kind: 'data', field } as AnyNode;
      }
      return reject('SOURCE_EXPRESSION', 'Only supported data bindings are allowed', node);
    }
    if (!ts.isJsxElement(node) && !ts.isJsxSelfClosingElement(node))
      return reject('SOURCE_ELEMENT', 'Expected a supported JSX element', node);
    const open = ts.isJsxElement(node) ? node.openingElement : node;
    const tagName = ts.isIdentifier(open.tagName) ? open.tagName.getText(file) : undefined;
    const bindingComponent = tagName ? dialect.bindings[tagName] : undefined;
    if (bindingComponent) {
      if (ts.isJsxElement(node))
        reject('SOURCE_COMPONENT', 'Binding components must be self-closing', open);
      if (open.typeArguments) reject('SOURCE_COMPONENT', 'Unsupported type arguments', open);
      const values: Record<string, string> = {};
      for (const attribute of open.attributes.properties) {
        if (
          !ts.isJsxAttribute(attribute) ||
          !attribute.initializer ||
          !ts.isStringLiteral(attribute.initializer)
        )
          return reject('SOURCE_ATTRIBUTE', 'Only string attributes are allowed', attribute);
        const key = attribute.name.getText(file);
        if (!bindingComponent.props.includes(key) || Object.hasOwn(values, key))
          return reject('SOURCE_ATTRIBUTE', 'Unsupported or duplicate attribute', attribute);
        values[key] = decodeHTMLStrict(attribute.initializer.text);
      }
      return bindingComponent.build(values);
    }
    const tag = tagName ? TAGS.find((tag) => tag === tagName) : undefined;
    if (!tag || open.typeArguments) return reject('SOURCE_TAG', 'Unsupported element', open);
    if (ts.isJsxElement(node) && node.closingElement.tagName.getText(file) !== tag)
      reject('SOURCE_TAG', 'Mismatched closing element', node);
    const props: Partial<Record<(typeof ATTRIBUTES)[number], string | undefined>> = {};
    for (const attribute of open.attributes.properties) {
      if (
        !ts.isJsxAttribute(attribute) ||
        !attribute.initializer ||
        !ts.isStringLiteral(attribute.initializer)
      )
        return reject(
          'SOURCE_ATTRIBUTE',
          'Only supported string attributes are allowed',
          attribute,
        );
      const key = ATTRIBUTES.find((key) => key === attribute.name.getText(file));
      if (!key || Object.hasOwn(props, key))
        return reject('SOURCE_ATTRIBUTE', 'Unsupported or duplicate attribute', attribute);
      props[key] = decodeHTMLStrict(attribute.initializer.text);
    }
    const children = ts.isJsxElement(node)
      ? node.children
          .map((child) => visit(child, depth + 1))
          .filter(
            (child) =>
              !dialect.filterWhitespaceText ||
              child.kind !== 'text' ||
              child.value.trim().length > 0,
          )
      : [];
    const parsedProps = propsSchema.safeParse(props);
    if (!parsedProps.success)
      return reject('SOURCE_ATTRIBUTE', 'Unsupported attribute value', open);
    return { kind: 'element', tag, props: parsedProps.data, children };
  }
  const root = visit(expression);
  if (root.kind !== 'element') fail('TREE_ROOT', 'Root must be an element', 'Profile.tsx');
  return { root };
}

/** Parses profile-source-v1 JSX into a profile-tree-v1. */
export function parseJsx(source: string): ProfileTree {
  const parsed = parse(source, v1);
  return { schemaVersion: VERSIONS.tree, root: parsed.root as ProfileNode & { kind: 'element' } };
}

/** Parses profile-source-v2 JSX (binding components) into a profile-tree-v2. */
export function parseJsxV2(source: string): ProfileTreeV2 {
  const parsed = parse(source, v2);
  return {
    schemaVersion: VERSIONS.treeV2,
    root: parsed.root as ProfileNodeV2 & { kind: 'element' },
  };
}

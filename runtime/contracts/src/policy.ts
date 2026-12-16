export const VERSIONS = Object.freeze({
  source: 'profile-source-v1',
  tree: 'profile-tree-v1',
  data: 'profile-data-v1',
  runtime: 'profile-runtime-v1',
  policy: 'profile-policy-v1',
  artifact: 'profile-artifact-v1',
  sourceV2: 'profile-source-v2',
  treeV2: 'profile-tree-v2',
  dataV2: 'profile-data-v2',
  runtimeV2: 'profile-runtime-v2',
  policyV2: 'profile-policy-v2',
  artifactV2: 'profile-artifact-v2',
  document: 'profile-document-v1',
  compiler: 'profile-compiler-v1',
  promptV3: 'profile-prompt-v3',
  promptV4: 'profile-prompt-v4',
});
export const LIMITS = Object.freeze({
  bundleBytes: 65536,
  sourceBytes: 32768,
  cssBytes: 16384,
  nodes: 500,
  depth: 24,
  cssRules: 100,
  cssDeclarations: 500,
  textBytes: 16384,
  sections: 20,
  selectorChars: 256,
  valueChars: 256,
  // profile-data-v2 limits (PROFILE_DOCUMENT_SPEC.md section 4).
  displayName: 200,
  tagline: 120,
  mood: 80,
  bio: 2000,
  sectionHeading: 120,
  sectionBody: 4000,
  lists: 10,
  listTitle: 80,
  listItems: 30,
  listItem: 200,
  facts: 5,
  factTitle: 80,
  factItems: 20,
  factLabel: 60,
  factValue: 200,
  links: 20,
  linkLabel: 80,
  linkUrl: 2048,
  avatarAlt: 200,
  // profile-document-v1 limits (section 5).
  components: 40,
  componentIdChars: 40,
  decorativeHeading: 80,
});
export const TAGS = [
  'main',
  'header',
  'footer',
  'section',
  'article',
  'div',
  'span',
  'p',
  'h1',
  'h2',
  'h3',
  'h4',
  'ul',
  'ol',
  'li',
  'strong',
  'em',
  'small',
  'br',
  'hr',
] as const;
export const ATTRIBUTES = ['className', 'id', 'title', 'role', 'aria-label', 'dir'] as const;
export const DATA_FIELDS = ['displayName', 'bio'] as const;
export const CSS_PROPERTIES =
  'color background background-color padding padding-top padding-bottom padding-left padding-right margin margin-top margin-bottom margin-left margin-right border border-color border-width border-style border-radius display gap row-gap column-gap grid-template-columns grid-template-rows flex-direction flex-wrap align-items justify-content width max-width min-width height min-height max-height font-family font-size font-weight line-height letter-spacing text-align text-decoration box-shadow opacity'.split(
    ' ',
  );
export const CSS_FUNCTIONS = [
  'rgb',
  'rgba',
  'hsl',
  'hsla',
  'min',
  'max',
  'clamp',
  'repeat',
] as const;
export const DATA_FIELDS_V2 = ['displayName', 'tagline', 'mood', 'bio'] as const;
export const CSS_PROPERTIES_V2 = [
  ...CSS_PROPERTIES,
  'text-transform',
  'list-style-type',
  'overflow',
  'overflow-wrap',
  'aspect-ratio',
  'object-fit',
  'grid-column',
] as const;
export const CSS_FUNCTIONS_V2 = [
  ...CSS_FUNCTIONS,
  'linear-gradient',
  'radial-gradient',
  'minmax',
] as const;
export const CSS_PSEUDO_CLASSES = ['hover', 'focus', 'focus-visible'] as const;
export const LIMITS_V1 = Object.freeze({
  bundleBytes: LIMITS.bundleBytes,
  sourceBytes: LIMITS.sourceBytes,
  cssBytes: LIMITS.cssBytes,
  nodes: LIMITS.nodes,
  depth: LIMITS.depth,
  cssRules: LIMITS.cssRules,
  cssDeclarations: LIMITS.cssDeclarations,
  textBytes: LIMITS.textBytes,
  sections: LIMITS.sections,
  selectorChars: LIMITS.selectorChars,
  valueChars: LIMITS.valueChars,
});
export const LIMITS_V2 = Object.freeze({ ...LIMITS_V1 });
export const CAPABILITIES = Object.freeze({
  tags: TAGS,
  attributes: ATTRIBUTES,
  dataFields: DATA_FIELDS,
  sectionsBinding: true,
  cssProperties: CSS_PROPERTIES,
  cssFunctions: CSS_FUNCTIONS,
  limits: LIMITS_V1,
});
export const CAPABILITIES_V2 = Object.freeze({
  tags: TAGS,
  attributes: ATTRIBUTES,
  dataFields: DATA_FIELDS_V2,
  contentBindings: ['section', 'list', 'facts', 'links', 'avatar'] as const,
  cssProperties: CSS_PROPERTIES_V2,
  cssFunctions: CSS_FUNCTIONS_V2,
  cssPseudoClasses: CSS_PSEUDO_CLASSES,
  limits: LIMITS_V2,
});

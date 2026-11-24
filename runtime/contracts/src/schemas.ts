import { z } from 'zod';
import { tryNormalizeExternalUrl } from './external-links.js';
import {
  ATTRIBUTES,
  CAPABILITIES,
  CAPABILITIES_V2,
  DATA_FIELDS,
  DATA_FIELDS_V2,
  LIMITS,
  TAGS,
  VERSIONS,
} from './policy.js';
export type ProfileNode =
  | { kind: 'text'; value: string }
  | { kind: 'data'; field: (typeof DATA_FIELDS)[number] }
  | { kind: 'sections' }
  | {
      kind: 'element';
      tag: (typeof TAGS)[number];
      props: z.infer<typeof propsSchema>;
      children: ProfileNode[];
    };
export const propsSchema = z.strictObject({
  className: z.string().max(256).optional(),
  dir: z.enum(['auto', 'ltr', 'rtl']).optional(),
  id: z.string().max(128).optional(),
  title: z.string().max(1024).optional(),
  role: z.enum(['main', 'region', 'article', 'list', 'listitem', 'presentation']).optional(),
  'aria-label': z.string().max(1024).optional(),
});
export const nodeSchema: z.ZodType<ProfileNode> = z.lazy(() =>
  z.discriminatedUnion('kind', [
    z.strictObject({ kind: z.literal('text'), value: z.string().max(LIMITS.textBytes) }),
    z.strictObject({ kind: z.literal('data'), field: z.enum(DATA_FIELDS) }),
    z.strictObject({ kind: z.literal('sections') }),
    elementSchema,
  ]),
);
export const elementSchema = z.strictObject({
  kind: z.literal('element'),
  tag: z.enum(TAGS),
  props: propsSchema,
  children: z.array(nodeSchema).max(LIMITS.nodes),
});
export const treeSchema = z.strictObject({
  schemaVersion: z.literal(VERSIONS.tree),
  root: elementSchema,
});
export const dataSchema = z.strictObject({
  schemaVersion: z.literal(VERSIONS.data),
  displayName: z.string().min(1).max(200),
  bio: z.string().max(LIMITS.textBytes),
  sections: z
    .array(
      z.strictObject({
        id: z.string().regex(/^[a-zA-Z0-9-]{1,64}$/),
        heading: z.string().min(1).max(200),
        body: z.string().max(LIMITS.textBytes),
      }),
    )
    .max(LIMITS.sections),
});
export const sourceSchema = z.strictObject({
  manifest: z.strictObject({
    schemaVersion: z.literal(VERSIONS.source),
    runtimeVersion: z.literal(VERSIONS.runtime),
    policyVersion: z.literal(VERSIONS.policy),
    entryPoint: z.literal('Profile.tsx'),
  }),
  files: z.strictObject({
    'Profile.tsx': z.string().max(LIMITS.sourceBytes),
    'styles.css': z.string().max(LIMITS.cssBytes),
  }),
});
export const runtimeDescriptorSchema = z.strictObject({
  runtimeVersion: z.literal(VERSIONS.runtime),
  policyVersion: z.literal(VERSIONS.policy),
  treeSchemaVersion: z.literal(VERSIONS.tree),
  code: z.string().max(1000000),
  sha256: z.string().regex(/^[a-f0-9]{64}$/),
});
export const artifactMetadataSchema = z.strictObject({
  artifactFormatVersion: z.literal(VERSIONS.artifact),
  sourceSchemaVersion: z.literal(VERSIONS.source),
  treeSchemaVersion: z.literal(VERSIONS.tree),
  dataSchemaVersion: z.literal(VERSIONS.data),
  runtimeVersion: z.literal(VERSIONS.runtime),
  policyVersion: z.literal(VERSIONS.policy),
  sourceDigest: z.string().regex(/^[a-f0-9]{64}$/),
  runtimeDigest: z.string().regex(/^[a-f0-9]{64}$/),
  htmlDigest: z.string().regex(/^[a-f0-9]{64}$/),
  headersDigest: z.string().regex(/^[a-f0-9]{64}$/),
});
export type SourceBundle = z.infer<typeof sourceSchema>;
export type ProfileTree = z.infer<typeof treeSchema>;
export type ProfileData = z.infer<typeof dataSchema>;
export type RuntimeDescriptor = z.infer<typeof runtimeDescriptorSchema>;
export type ArtifactMetadata = z.infer<typeof artifactMetadataSchema>;

// ── profile-data-v2, profile-tree-v2 and version 2 descriptors ────────────────

export type ProfileNodeV2 =
  | { kind: 'text'; value: string }
  | { kind: 'data'; field: (typeof DATA_FIELDS_V2)[number] }
  | { kind: 'sections' }
  | {
      kind: 'element';
      tag: (typeof TAGS)[number];
      props: z.infer<typeof propsSchema>;
      children: ProfileNodeV2[];
    }
  | { kind: 'section'; ref: string; variant: 'plain' | 'quote' | 'highlight' }
  | { kind: 'list'; ref: string; presentation: 'bullets' | 'numbered' | 'chips' }
  | { kind: 'facts'; ref: string; presentation: 'rows' | 'grid' }
  | { kind: 'links'; presentation: 'buttons' | 'list' }
  | { kind: 'avatar'; shape: 'circle' | 'rounded' | 'square' };

export const collectionIdSchema = z.string().regex(/^[a-z0-9-]{1,40}$/);
export const profileSectionV2Schema = z.strictObject({
  id: collectionIdSchema,
  heading: z.string().min(1).max(LIMITS.sectionHeading),
  body: z.string().max(LIMITS.sectionBody),
});
export const profileListV2Schema = z.strictObject({
  id: collectionIdSchema,
  title: z.string().min(1).max(LIMITS.listTitle),
  items: z.array(z.string().min(1).max(LIMITS.listItem)).max(LIMITS.listItems),
});
export const profileFactsV2Schema = z.strictObject({
  id: collectionIdSchema,
  title: z.string().max(LIMITS.factTitle),
  items: z
    .array(
      z.strictObject({
        label: z.string().min(1).max(LIMITS.factLabel),
        value: z.string().min(1).max(LIMITS.factValue),
      }),
    )
    .max(LIMITS.factItems),
});
export const profileLinkV2Schema = z.strictObject({
  id: collectionIdSchema,
  label: z.string().min(1).max(LIMITS.linkLabel),
  url: z
    .string()
    .min(1)
    .max(LIMITS.linkUrl)
    .superRefine((value, context) => {
      if (tryNormalizeExternalUrl(value) === undefined)
        context.addIssue({
          code: 'custom',
          message:
            'Links must be absolute https URLs on a public hostname without credentials or IP literals.',
        });
    }),
});
export const profileAvatarV2Schema = z.strictObject({
  assetId: z.string().regex(/^[0-9a-f]{32}$/),
  alt: z.string().min(1).max(LIMITS.avatarAlt),
});
export const dataV2Schema = z.strictObject({
  schemaVersion: z.literal(VERSIONS.dataV2),
  displayName: z.string().min(1).max(LIMITS.displayName),
  tagline: z.string().max(LIMITS.tagline),
  mood: z.string().max(LIMITS.mood),
  bio: z.string().max(LIMITS.bio),
  sections: z.array(profileSectionV2Schema).max(LIMITS.sections),
  lists: z.array(profileListV2Schema).max(LIMITS.lists),
  facts: z.array(profileFactsV2Schema).max(LIMITS.facts),
  links: z.array(profileLinkV2Schema).max(LIMITS.links).default([]),
  avatar: profileAvatarV2Schema.nullable().optional(),
});
export const nodeV2Schema: z.ZodType<ProfileNodeV2> = z.lazy(() =>
  z.discriminatedUnion('kind', [
    z.strictObject({ kind: z.literal('text'), value: z.string().max(LIMITS.textBytes) }),
    z.strictObject({ kind: z.literal('data'), field: z.enum(DATA_FIELDS_V2) }),
    z.strictObject({ kind: z.literal('sections') }),
    z.strictObject({
      kind: z.literal('section'),
      ref: collectionIdSchema,
      variant: z.enum(['plain', 'quote', 'highlight']),
    }),
    z.strictObject({
      kind: z.literal('list'),
      ref: collectionIdSchema,
      presentation: z.enum(['bullets', 'numbered', 'chips']),
    }),
    z.strictObject({
      kind: z.literal('facts'),
      ref: collectionIdSchema,
      presentation: z.enum(['rows', 'grid']),
    }),
    z.strictObject({
      kind: z.literal('links'),
      presentation: z.enum(['buttons', 'list']),
    }),
    z.strictObject({
      kind: z.literal('avatar'),
      shape: z.enum(['circle', 'rounded', 'square']),
    }),
    elementV2Schema,
  ]),
);
export const elementV2Schema = z.strictObject({
  kind: z.literal('element'),
  tag: z.enum(TAGS),
  props: propsSchema,
  children: z.array(nodeV2Schema).max(LIMITS.nodes),
});
export const treeV2Schema = z.strictObject({
  schemaVersion: z.literal(VERSIONS.treeV2),
  root: elementV2Schema,
});
export const sourceV2ManifestSchema = z.strictObject({
  schemaVersion: z.literal(VERSIONS.sourceV2),
  runtimeVersion: z.literal(VERSIONS.runtimeV2),
  policyVersion: z.literal(VERSIONS.policyV2),
  entryPoint: z.enum(['profile.json', 'Profile.tsx']),
  authoring: z.enum(['document', 'code']),
});
export const sourceV2Schema = z
  .strictObject({
    manifest: sourceV2ManifestSchema,
    files: z.strictObject({
      'profile.json': z.string().max(LIMITS.sourceBytes).optional(),
      'Profile.tsx': z.string().max(LIMITS.sourceBytes).optional(),
      'styles.css': z.string().max(LIMITS.cssBytes).optional(),
    }),
  })
  .superRefine((bundle, context) => {
    const document = bundle.manifest.authoring === 'document';
    const required = document ? ['profile.json'] : ['Profile.tsx', 'styles.css'];
    for (const file of required)
      if (!(file in bundle.files))
        context.addIssue({
          code: 'custom',
          path: ['files', file],
          message: 'A ' + bundle.manifest.authoring + ' bundle requires ' + file,
        });
    if (bundle.manifest.entryPoint !== (document ? 'profile.json' : 'Profile.tsx'))
      context.addIssue({
        code: 'custom',
        path: ['manifest', 'entryPoint'],
        message: 'manifest.entryPoint does not match the authoring mode.',
      });
    if (document && ('Profile.tsx' in bundle.files || 'styles.css' in bundle.files))
      context.addIssue({
        code: 'custom',
        path: ['files'],
        message: 'A document bundle only carries profile.json.',
      });
  });
export const runtimeDescriptorV2Schema = z.strictObject({
  runtimeVersion: z.literal(VERSIONS.runtimeV2),
  policyVersion: z.literal(VERSIONS.policyV2),
  treeSchemaVersion: z.literal(VERSIONS.treeV2),
  code: z.string().max(1000000),
  sha256: z.string().regex(/^[a-f0-9]{64}$/),
});
export const artifactMetadataV2Schema = z.strictObject({
  artifactFormatVersion: z.literal(VERSIONS.artifactV2),
  sourceSchemaVersion: z.literal(VERSIONS.sourceV2),
  documentSchemaVersion: z.literal(VERSIONS.document),
  compilerVersion: z.literal(VERSIONS.compiler),
  treeSchemaVersion: z.literal(VERSIONS.treeV2),
  dataSchemaVersion: z.literal(VERSIONS.dataV2),
  runtimeVersion: z.literal(VERSIONS.runtimeV2),
  policyVersion: z.literal(VERSIONS.policyV2),
  sourceDigest: z.string().regex(/^[a-f0-9]{64}$/),
  runtimeDigest: z.string().regex(/^[a-f0-9]{64}$/),
  htmlDigest: z.string().regex(/^[a-f0-9]{64}$/),
  headersDigest: z.string().regex(/^[a-f0-9]{64}$/),
});
export type SourceBundleV2 = z.infer<typeof sourceV2Schema>;
export type ProfileDataV2 = z.infer<typeof dataV2Schema>;
export type ProfileSectionV2 = z.infer<typeof profileSectionV2Schema>;
export type ProfileListV2 = z.infer<typeof profileListV2Schema>;
export type ProfileFactsV2 = z.infer<typeof profileFactsV2Schema>;
export type ProfileLinkV2 = z.infer<typeof profileLinkV2Schema>;
export type ProfileAvatarV2 = z.infer<typeof profileAvatarV2Schema>;
export type ProfileTreeV2 = z.infer<typeof treeV2Schema>;
export type RuntimeDescriptorV2 = z.infer<typeof runtimeDescriptorV2Schema>;
export type ArtifactMetadataV2 = z.infer<typeof artifactMetadataV2Schema>;

export const capabilityPolicySchema = z.strictObject({
  schemaVersion: z.literal('profile-capability-policy-v1'),
  policyVersion: z.literal(VERSIONS.policy),
  tags: z.array(z.enum(TAGS)).min(1),
  attributes: z.array(z.enum(ATTRIBUTES)),
  dataFields: z.array(z.enum(DATA_FIELDS)),
  sectionsBinding: z.literal(true),
  cssProperties: z.array(z.string().min(1)),
  cssFunctions: z.array(z.string().min(1)),
  limits: z.strictObject({
    bundleBytes: z.number().int().positive(),
    sourceBytes: z.number().int().positive(),
    cssBytes: z.number().int().positive(),
    nodes: z.number().int().positive(),
    depth: z.number().int().positive(),
    cssRules: z.number().int().positive(),
    cssDeclarations: z.number().int().positive(),
    textBytes: z.number().int().positive(),
    sections: z.number().int().positive(),
    selectorChars: z.number().int().positive(),
    valueChars: z.number().int().positive(),
  }),
});
export type CapabilityPolicy = z.infer<typeof capabilityPolicySchema>;
export const capabilityPolicy: CapabilityPolicy = capabilityPolicySchema.parse({
  schemaVersion: 'profile-capability-policy-v1',
  policyVersion: VERSIONS.policy,
  ...CAPABILITIES,
});

export const capabilityPolicyV2Schema = z.strictObject({
  schemaVersion: z.literal('profile-capability-policy-v2'),
  policyVersion: z.literal(VERSIONS.policyV2),
  tags: z.array(z.enum(TAGS)).min(1),
  attributes: z.array(z.enum(ATTRIBUTES)),
  dataFields: z.array(z.enum(DATA_FIELDS_V2)),
  contentBindings: z.array(z.enum(['section', 'list', 'facts', 'links', 'avatar'])),
  cssProperties: z.array(z.string().min(1)),
  cssFunctions: z.array(z.string().min(1)),
  cssPseudoClasses: z.array(z.string().min(1)),
  limits: z.strictObject({
    bundleBytes: z.number().int().positive(),
    sourceBytes: z.number().int().positive(),
    cssBytes: z.number().int().positive(),
    nodes: z.number().int().positive(),
    depth: z.number().int().positive(),
    cssRules: z.number().int().positive(),
    cssDeclarations: z.number().int().positive(),
    textBytes: z.number().int().positive(),
    sections: z.number().int().positive(),
    selectorChars: z.number().int().positive(),
    valueChars: z.number().int().positive(),
  }),
});
export type CapabilityPolicyV2 = z.infer<typeof capabilityPolicyV2Schema>;
export const capabilityPolicyV2: CapabilityPolicyV2 = capabilityPolicyV2Schema.parse({
  schemaVersion: 'profile-capability-policy-v2',
  policyVersion: VERSIONS.policyV2,
  ...CAPABILITIES_V2,
});

export const SCHEMAS = {
  policy: capabilityPolicySchema,
  source: sourceSchema,
  tree: treeSchema,
  data: dataSchema,
  runtime: runtimeDescriptorSchema,
  artifact: artifactMetadataSchema,
  policyV2: capabilityPolicyV2Schema,
  sourceV2: sourceV2Schema,
  treeV2: treeV2Schema,
  dataV2: dataV2Schema,
  runtimeV2: runtimeDescriptorV2Schema,
  artifactV2: artifactMetadataV2Schema,
};

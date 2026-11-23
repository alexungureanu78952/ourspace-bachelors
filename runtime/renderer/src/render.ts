import { createElement } from 'react';
import type { ReactNode } from 'react';
import { normalizeExternalUrl } from '../../contracts/src/external-links.js';
import { VERSIONS } from '../../contracts/src/policy.js';
import type {
  ProfileData,
  ProfileDataV2,
  ProfileNode,
  ProfileNodeV2,
  ProfileTree,
  ProfileTreeV2,
} from '../../contracts/src/schemas.js';
// This renderer accepts validated contracts from a trusted producer, not arbitrary browser input.
export function renderProfile(
  tree: ProfileTree | ProfileTreeV2,
  data: ProfileData | ProfileDataV2,
  assetOrigin = '',
): ReactNode {
  if (tree.schemaVersion === VERSIONS.treeV2)
    return renderProfileV2(tree, data as ProfileDataV2, assetOrigin);
  return renderProfileV1(tree, data as ProfileData);
}

function renderProfileV1(tree: ProfileTree, data: ProfileData): ReactNode {
  function render(node: ProfileNode, key: string): ReactNode {
    switch (node.kind) {
      case 'text':
        return node.value;
      case 'data':
        return data[node.field];
      case 'sections':
        return data.sections.map((section) =>
          createElement(
            'section',
            { key: section.id, className: 'ourspace-section' },
            createElement('h2', null, section.heading),
            createElement('p', null, section.body),
          ),
        );
      case 'element':
        return createElement(
          node.tag,
          { ...node.props, key },
          ...node.children.map((child, index) => render(child, key + '.' + String(index))),
        );
    }
  }
  return render(tree.root, 'root');
}

function renderProfileV2(tree: ProfileTreeV2, data: ProfileDataV2, assetOrigin: string): ReactNode {
  // "sections" renders the items that no explicit section component placed.
  const placed = new Set<string>();
  const collect = (node: ProfileNodeV2): void => {
    if (node.kind === 'section') placed.add(node.ref);
    if (node.kind === 'element') for (const child of node.children) collect(child);
  };
  collect(tree.root);

  function render(node: ProfileNodeV2, key: string): ReactNode {
    switch (node.kind) {
      case 'text':
        return node.value;
      case 'data':
        return data[node.field];
      case 'sections':
        return data.sections
          .filter((section) => !placed.has(section.id))
          .map((section) =>
            createElement(
              'section',
              { key: section.id, className: 'os-section' },
              createElement('h2', null, section.heading),
              createElement('p', null, section.body),
            ),
          );
      case 'section': {
        const section = data.sections.find((item) => item.id === node.ref);
        if (!section) return null;
        return createElement(
          'section',
          { key, className: 'os-section os-variant-' + node.variant },
          createElement('h2', null, section.heading),
          createElement('p', null, section.body),
        );
      }
      case 'list': {
        const list = data.lists.find((item) => item.id === node.ref);
        if (!list) return null;
        const items = list.items.map((item, index) => createElement('li', { key: index }, item));
        return createElement(
          'section',
          { key, className: 'os-list os-list-' + node.presentation },
          createElement('h2', null, list.title),
          createElement(node.presentation === 'numbered' ? 'ol' : 'ul', null, ...items),
        );
      }
      case 'facts': {
        const facts = data.facts.find((item) => item.id === node.ref);
        if (!facts) return null;
        // Facts are deliberately just label/value pairs; a group title added noise without meaning.
        const rows = createElement(
          'dl',
          { className: 'os-facts-' + node.presentation },
          ...facts.items.map((item, index) =>
            createElement(
              'div',
              { key: index },
              createElement('dt', null, createElement('strong', null, item.label)),
              createElement('dd', null, item.value),
            ),
          ),
        );
        return createElement('section', { key, className: 'os-facts' }, rows);
      }
      case 'avatar': {
        const avatar = data.avatar;
        if (!avatar || !assetOrigin) return null;
        return createElement('img', {
          key,
          className: 'os-avatar os-avatar-' + node.shape,
          src: assetOrigin + '/assets/' + avatar.assetId,
          alt: avatar.alt,
          width: 512,
          height: 512,
          loading: 'lazy',
          decoding: 'async',
        });
      }
      case 'links': {
        const links = data.links ?? [];
        if (links.length === 0) return null;
        const items = links.map((link, index) => {
          const href = normalizeExternalUrl(link.url);
          const host = new URL(href).hostname;
          return createElement(
            'li',
            { key: index },
            createElement(
              'a',
              {
                href,
                target: '_blank',
                rel: 'noopener noreferrer nofollow ugc',
                referrerPolicy: 'no-referrer',
              },
              link.label + ' (' + host + ')',
            ),
          );
        });
        return createElement(
          'nav',
          {
            key,
            className: 'os-links os-links-' + node.presentation,
            'aria-label': 'Links',
          },
          createElement('ul', null, ...items),
        );
      }
      case 'element':
        return createElement(
          node.tag,
          { ...node.props, key },
          ...node.children.map((child, index) => render(child, key + '.' + String(index))),
        );
    }
  }
  return render(tree.root, 'root');
}

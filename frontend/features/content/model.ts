import type { ProfileContent } from '@/shared/api/types';

export function newId(prefix: string): string {
  return (prefix + '-' + Math.random().toString(36).slice(2, 8)).slice(0, 40);
}

export function cleanContent(content: ProfileContent): ProfileContent {
  return {
    ...content,
    displayName: content.displayName.trim(),
    sections: content.sections
      .filter((section) => section.heading.trim())
      .map((section) => ({
        ...section,
        heading: section.heading.trim(),
        body: section.body.trim(),
      })),
    lists: content.lists
      .filter((list) => list.title.trim())
      .map((list) => ({
        ...list,
        title: list.title.trim(),
        items: list.items.map((item) => item.trim()).filter(Boolean),
      })),
    facts: (() => {
      const items = content.facts
        .flatMap((group) => group.items)
        .filter((item) => item.label.trim() && item.value.trim())
        .map((item) => ({ label: item.label.trim(), value: item.value.trim() }));
      return items.length > 0 ? [{ id: content.facts[0]?.id ?? 'facts', title: '', items }] : [];
    })(),
    links: content.links
      .filter((link) => link.label.trim() && link.url.trim())
      .map((link) => ({
        ...link,
        label: link.label.trim(),
        url: link.url.trim(),
      })),
    avatar:
      content.avatar && content.avatar.alt.trim()
        ? { ...content.avatar, alt: content.avatar.alt.trim() }
        : null,
  };
}

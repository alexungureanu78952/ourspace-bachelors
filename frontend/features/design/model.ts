import { documentSchema } from '../../../runtime/document/src/schema.js';

export const POLL_MS = 1000;
export const POLL_LIMIT = 120;

export type Authoring = 'document' | 'code';

export type DocumentParseResult =
  { success: true; value: unknown } | { success: false; error: string };

export function pretty(name: string, value: string): string {
  if (!name.endsWith('.json')) return value;
  try {
    return JSON.stringify(JSON.parse(value) as unknown, null, 2);
  } catch {
    return value;
  }
}

export function parseDocument(
  text: string,
  invalidJson: string,
  invalidDocument: string,
): DocumentParseResult {
  let value: unknown;
  try {
    value = JSON.parse(text) as unknown;
  } catch {
    return { success: false, error: invalidJson };
  }
  const parsed = documentSchema.safeParse(value);
  if (parsed.success) return { success: true, value: parsed.data };
  const issues = parsed.error.issues
    .slice(0, 8)
    .map((issue) => `${issue.path.join('.') || 'document'}: ${issue.message}`);
  return {
    success: false,
    error: [invalidDocument, ...issues].join('\n'),
  };
}

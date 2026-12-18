import type { Translations } from '@/shared/i18n';
import { GraphApiError } from './api';

export type ConfirmAction = { kind: 'remove' | 'block'; accountId: string };

export function actionError(caught: unknown, t: Translations['friends']): string {
  if (caught instanceof GraphApiError) {
    if (caught.status === 403) return t.interactionBlocked;
    if (caught.status === 404) return t.targetUnavailable;
    if (caught.status === 409) return t.requestChanged;
  }
  return t.actionFailed;
}

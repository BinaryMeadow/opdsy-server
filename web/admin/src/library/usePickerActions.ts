import type { UseMutationResult } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { CollectionAction } from './collectionsApi';
import { useCollectionAction } from './collectionsApi';
import type { Feedback } from './PickerRows';
import type { WebCollectionSummary } from './types';

interface PickerActions {
  action: UseMutationResult<unknown, Error, CollectionAction>;
  overrides: ReadonlyMap<number, boolean>;
  feedback: Feedback | null;
  isChecked: (id: number) => boolean;
  toggle: (collection: WebCollectionSummary) => void;
  create: (name: string, done: () => void) => void;
  undo: (change: CollectionAction) => void;
  clearFeedback: () => void;
}

/** Toggle, create and undo for one book, with optimistic ticks while each change saves. */
export function usePickerActions(
  publicationId: number,
  contains: ReadonlySet<number>,
): PickerActions {
  const { t } = useTranslation();
  const action = useCollectionAction();
  const [overrides, setOverrides] = useState<ReadonlyMap<number, boolean>>(new Map());
  const [feedback, setFeedback] = useState<Feedback | null>(null);
  const isChecked = (id: number): boolean => overrides.get(id) ?? contains.has(id);

  const toggle = (collection: WebCollectionSummary): void => {
    const add = !isChecked(collection.id);
    setOverrides((current) => new Map(current).set(collection.id, add));
    action.mutate(
      { kind: add ? 'add' : 'remove', id: collection.id, publicationIds: [publicationId] },
      {
        onSuccess: () => {
          setFeedback({
            message: add
              ? t('library.picker.added', { name: collection.name })
              : t('library.picker.removed', { name: collection.name }),
            undo: {
              kind: add ? 'remove' : 'add',
              id: collection.id,
              publicationIds: [publicationId],
            },
          });
        },
        onSettled: () => {
          setOverrides((current) => {
            const next = new Map(current);
            next.delete(collection.id);
            return next;
          });
        },
      },
    );
  };

  const create = (name: string, done: () => void): void => {
    action.mutate(
      {
        kind: 'create',
        fields: { name, description: null, showOnHome: false },
        publicationIds: [publicationId],
      },
      {
        onSuccess: (created) => {
          done();
          setFeedback({
            message: t('library.picker.created', { name }),
            undo: { kind: 'delete', id: (created as WebCollectionSummary).id },
          });
        },
      },
    );
  };

  const undo = (change: CollectionAction): void => {
    action.mutate(change, {
      onSuccess: () => {
        setFeedback({ message: t('library.picker.undone'), undo: null });
      },
    });
  };

  const clearFeedback = (): void => {
    setFeedback(null);
  };

  return { action, overrides, feedback, isChecked, toggle, create, undo, clearFeedback };
}

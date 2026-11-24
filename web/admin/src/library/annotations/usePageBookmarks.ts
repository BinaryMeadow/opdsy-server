import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useAnnotations, useDeleteAnnotation, useSaveAnnotation } from './api';
import type { WebAnnotation } from './model';
import { createPageBookmark } from './model';

interface Options {
  publicationId: number;
  identifier: string;
  pages: readonly number[];
  count: number;
}

interface PageBookmarks {
  annotations: WebAnnotation[];
  bookmarked: boolean;
  toggle: () => void;
  listOpen: boolean;
  setListOpen: (open: boolean) => void;
}

export function usePageBookmarks({
  publicationId,
  identifier,
  pages,
  count,
}: Options): PageBookmarks {
  const { t } = useTranslation();
  const list = useAnnotations(publicationId);
  const save = useSaveAnnotation(publicationId);
  const remove = useDeleteAnnotation(publicationId);
  const [listOpen, setListOpen] = useState(false);
  const annotations = (list.data ?? []).filter((item) => item.page !== null);
  const current = annotations.filter(
    (item) => item.kind === 'bookmark' && item.page !== null && pages.includes(item.page),
  );
  const toggle = (): void => {
    if (current.length > 0) {
      for (const item of current) {
        remove.mutate(item.id);
      }
      return;
    }
    const page = pages[0];
    if (page === undefined) {
      return;
    }
    save.mutate(
      createPageBookmark({
        scope: identifier,
        page,
        text: t('library.reader.annotationPage', { page: page + 1 }),
        progression: count > 0 ? page / count : 0,
      }),
    );
  };
  return { annotations, bookmarked: current.length > 0, toggle, listOpen, setListOpen };
}

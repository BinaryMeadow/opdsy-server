import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ReaderButton } from './ReaderShell';

interface PageBookmarkButtonsProps {
  bookmarked: boolean;
  listOpen: boolean;
  onToggle: () => void;
  onToggleList: () => void;
}

export function PageBookmarkButtons({
  bookmarked,
  listOpen,
  onToggle,
  onToggleList,
}: PageBookmarkButtonsProps): ReactNode {
  const { t } = useTranslation();
  return (
    <>
      <ReaderButton
        icon="list"
        label={t('library.reader.bookmarks')}
        pressed={listOpen}
        onClick={onToggleList}
      />
      <ReaderButton
        icon="bookmark"
        label={bookmarked ? t('library.reader.removeBookmark') : t('library.reader.addBookmark')}
        pressed={bookmarked}
        onClick={onToggle}
      />
    </>
  );
}

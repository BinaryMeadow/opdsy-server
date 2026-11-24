import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ErrorMessage } from '../components/Feedback';
import { Icon } from '../components/Icon';
import ui from '../styles/ui.module.css';
import { useFavourite } from './api';
import styles from './book.module.css';
import type { WebPublicationDetail } from './types';

export function FavouriteButton({ detail }: { detail: WebPublicationDetail }): ReactNode {
  const { t } = useTranslation();
  const favourite = useFavourite(detail.card.id);
  return (
    <>
      <button
        type="button"
        className={ui.button}
        aria-pressed={detail.favourite}
        disabled={favourite.isPending}
        onClick={() => {
          favourite.mutate(!detail.favourite);
        }}
      >
        <Icon name="heart" size={18} className={detail.favourite ? styles.favourited : undefined} />
        {detail.favourite ? t('library.book.unfavourite') : t('library.book.favourite')}
      </button>
      {favourite.isError ? <ErrorMessage error={favourite.error} /> : null}
    </>
  );
}

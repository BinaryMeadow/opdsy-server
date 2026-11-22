import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useCoverAction } from '../api/publications';
import type { PublicationDetail } from '../api/types';
import { Status } from '../components/Feedback';
import { FileUploadForm } from '../components/FileUploadForm';
import styles from '../styles/ui.module.css';
import coverStyles from './CoverPanel.module.css';
import { Icon } from '../components/Icon';

export function CoverPanel({ publication }: { publication: PublicationDetail }): ReactNode {
  const { t } = useTranslation();
  const action = useCoverAction(publication.id);
  const [revision, setRevision] = useState(0);
  const run = (next: File | null): void => {
    action.mutate(next, {
      onSuccess: () => {
        setRevision((value) => value + 1);
      },
    });
  };
  return (
    <div className={coverStyles.layout}>
      <div className={coverStyles.frame}>
        {publication.hasCover ? (
          <img
            className={coverStyles.image}
            src={`/api/admin/publications/${String(publication.id)}/cover?v=${String(revision)}`}
            alt={t('cover.alt', { title: publication.title })}
            data-testid="cover-image"
          />
        ) : (
          <p className={styles.muted}>{t('cover.none')}</p>
        )}
      </div>
      <FileUploadForm
        accept="image/jpeg,image/png,image/webp,image/gif"
        icon="image"
        chooseLabel={t('cover.choose')}
        hint={t('cover.hint')}
        submitLabel={t('cover.upload')}
        busy={action.isPending}
        error={action.error}
        onSubmit={run}
        actions={
          <>
            {publication.customCover ? (
              <button
                type="button"
                className={styles.button}
                disabled={action.isPending}
                onClick={() => {
                  run(null);
                }}
              >
                <Icon name="retry" size={18} />
                {t('cover.reset')}
              </button>
            ) : null}
            <Status tone="success" message={action.isSuccess ? t('cover.saved') : null} />
          </>
        }
      />
    </div>
  );
}

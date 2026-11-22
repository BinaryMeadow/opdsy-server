import type { ReactNode } from 'react';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useCoverAction } from '../api/publications';
import type { PublicationDetail } from '../api/types';
import { ErrorMessage, Status } from '../components/Feedback';
import styles from '../styles/ui.module.css';
import coverStyles from './CoverPanel.module.css';
import { Icon } from '../components/Icon';

export function CoverPanel({ publication }: { publication: PublicationDetail }): ReactNode {
  const { t } = useTranslation();
  const inputId = useId();
  const action = useCoverAction(publication.id);
  const [file, setFile] = useState<File | null>(null);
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
      <form
        className={styles.stack}
        onSubmit={(event) => {
          event.preventDefault();
          if (file !== null) {
            run(file);
          }
        }}
      >
        {action.isError ? <ErrorMessage error={action.error} /> : null}
        <div className={styles.field}>
          <label className={styles.label} htmlFor={inputId}>
            <Icon name="image" size={18} />
            {t('cover.choose')}
          </label>
          <input
            id={inputId}
            type="file"
            accept="image/jpeg,image/png,image/webp,image/gif"
            aria-describedby={`${inputId}-hint`}
            onChange={(event) => {
              setFile(event.target.files?.[0] ?? null);
            }}
          />
          <span id={`${inputId}-hint`} className={styles.hint}>
            {t('cover.hint')}
          </span>
        </div>
        <div className={styles.row}>
          <button
            type="submit"
            className={styles.primary}
            disabled={file === null || action.isPending}
          >
            <Icon name="upload" size={18} />
            {t('cover.upload')}
          </button>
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
        </div>
      </form>
    </div>
  );
}

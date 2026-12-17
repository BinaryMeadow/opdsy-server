import type { ReactNode } from 'react';
import { useEffect } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { cx } from '../../components/format';
import { Icon } from '../../components/Icon';
import ui from '../../styles/ui.module.css';
import styles from './reader.module.css';

const TONES = {
  light: styles.light,
  sepia: styles.sepia,
  dark: styles.dark,
  black: styles.black,
};

interface ReaderShellProps {
  publicationId: number;
  title: string;
  progress: number | null;
  controls?: ReactNode;
  tone?: 'dark' | 'light' | 'sepia' | 'black' | undefined;
  chromeHidden?: boolean;
  children: ReactNode;
}

export function ReaderShell({
  publicationId,
  title,
  progress,
  controls,
  tone,
  chromeHidden = false,
  children,
}: ReaderShellProps): ReactNode {
  const { t } = useTranslation();
  useEffect(() => {
    document.title = t('library.documentTitle', { page: title });
  }, [t, title]);
  const percent = progress === null ? null : Math.round(progress * 100);
  return (
    <div
      className={cx(
        styles.reader,
        tone === undefined ? undefined : TONES[tone],
        chromeHidden && styles.clean,
      )}
    >
      <header className={cx(styles.bar, styles.chrome)} inert={chromeHidden}>
        <Link
          to={`/books/${String(publicationId)}`}
          className={cx(ui.ghost, styles.back)}
          aria-label={t('library.reader.close')}
          title={t('library.reader.close')}
        >
          <Icon name="arrow-left" size={20} className={ui.flip} />
        </Link>
        <h1 className={styles.title}>{title}</h1>
        {percent === null ? null : (
          <span className={styles.percent} aria-live="polite">
            {t('library.progress.percent', { percent })}
          </span>
        )}
        <div className={styles.controls}>{controls}</div>
      </header>
      <main className={styles.body} id="main">
        {children}
      </main>
    </div>
  );
}

interface ToggleProps {
  icon: Parameters<typeof Icon>[0]['name'];
  label: string;
  pressed?: boolean;
  disabled?: boolean;
  className?: string | undefined;
  onClick: () => void;
}

export function ReaderButton({
  icon,
  label,
  pressed,
  disabled,
  className,
  onClick,
}: ToggleProps): ReactNode {
  return (
    <button
      type="button"
      className={cx(styles.tool, pressed === true && styles.toolActive, className)}
      aria-label={label}
      title={label}
      aria-pressed={pressed}
      disabled={disabled}
      onClick={onClick}
    >
      <Icon name={icon} size={20} />
    </button>
  );
}

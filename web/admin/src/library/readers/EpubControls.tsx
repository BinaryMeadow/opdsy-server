import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { cx } from '../../components/format';
import type { EpubTheme } from './epubFrame';
import { EPUB_THEMES } from './epubFrame';
import styles from './reader.module.css';
import { ReaderButton } from './ReaderShell';
import { speechSupported } from './speaker';

interface EpubControlsProps {
  theme: EpubTheme;
  fontSize: number;
  tocOpen: boolean;
  notesOpen: boolean;
  bookmarked: boolean;
  speechOpen: boolean;
  onTheme: (theme: EpubTheme) => void;
  onFontSize: (size: number) => void;
  onToggleToc: () => void;
  onToggleNotes: () => void;
  onToggleBookmark: () => void;
  onToggleSpeech: () => void;
}

const SWATCHES: Record<EpubTheme, string | undefined> = {
  light: styles.swatchLight,
  sepia: styles.swatchSepia,
  dark: styles.swatchDark,
  black: styles.swatchBlack,
};

export function EpubControls({
  theme,
  fontSize,
  tocOpen,
  notesOpen,
  bookmarked,
  speechOpen,
  onTheme,
  onFontSize,
  onToggleToc,
  onToggleNotes,
  onToggleBookmark,
  onToggleSpeech,
}: EpubControlsProps): ReactNode {
  const { t } = useTranslation();
  const labels: Record<EpubTheme, string> = {
    light: t('library.reader.themeLight'),
    sepia: t('library.reader.themeSepia'),
    dark: t('library.reader.themeDark'),
    black: t('library.reader.themeBlack'),
  };
  return (
    <>
      <ReaderButton
        icon="list"
        label={t('library.reader.contents')}
        pressed={tocOpen}
        onClick={onToggleToc}
      />
      <ReaderButton
        icon="highlighter"
        label={t('library.reader.annotations')}
        pressed={notesOpen}
        onClick={onToggleNotes}
      />
      <ReaderButton
        icon="bookmark"
        label={bookmarked ? t('library.reader.removeBookmark') : t('library.reader.addBookmark')}
        pressed={bookmarked}
        onClick={onToggleBookmark}
      />
      {speechSupported() ? (
        <ReaderButton
          icon="speaker"
          label={t('library.reader.readAloud')}
          pressed={speechOpen}
          onClick={onToggleSpeech}
        />
      ) : null}
      <div className={styles.fontGroup} role="group" aria-label={t('library.reader.textSize')}>
        <button
          type="button"
          className={cx(styles.tool, styles.small)}
          aria-label={t('library.reader.smaller')}
          title={t('library.reader.smaller')}
          disabled={fontSize <= 70}
          onClick={() => {
            onFontSize(fontSize - 10);
          }}
        >
          {t('library.reader.letter')}
        </button>
        <span className={styles.fontValue}>
          {t('library.reader.fontSize', { value: fontSize })}
        </span>
        <button
          type="button"
          className={styles.tool}
          aria-label={t('library.reader.larger')}
          title={t('library.reader.larger')}
          disabled={fontSize >= 220}
          onClick={() => {
            onFontSize(fontSize + 10);
          }}
        >
          {t('library.reader.letter')}
        </button>
      </div>
      <div className={styles.themes} role="group" aria-label={t('library.reader.theme')}>
        {EPUB_THEMES.map((value) => (
          <button
            key={value}
            type="button"
            className={cx(styles.swatch, SWATCHES[value], theme === value && styles.swatchActive)}
            aria-pressed={theme === value}
            aria-label={labels[value]}
            title={labels[value]}
            onClick={() => {
              onTheme(value);
            }}
          />
        ))}
      </div>
    </>
  );
}

interface EpubFooterProps {
  chapter: number;
  count: number;
  rtl: boolean;
  onStep: (delta: number) => void;
}

export function EpubFooter({ chapter, count, rtl, onStep }: EpubFooterProps): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={styles.footer}>
      <ReaderButton
        icon={rtl ? 'arrow-right' : 'arrow-left'}
        label={t('library.reader.previousChapter')}
        disabled={chapter <= 0}
        onClick={() => {
          onStep(-1);
        }}
      />
      <span className={styles.pageLabel}>
        {t('library.reader.chapterOf', { chapter: chapter + 1, count })}
      </span>
      <ReaderButton
        icon={rtl ? 'arrow-left' : 'arrow-right'}
        label={t('library.reader.nextChapter')}
        disabled={chapter >= count - 1}
        onClick={() => {
          onStep(1);
        }}
      />
    </div>
  );
}

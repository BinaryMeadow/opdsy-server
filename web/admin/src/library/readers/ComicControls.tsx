import type { ReactNode } from 'react';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import type { Move } from './comicNav';
import styles from './reader.module.css';
import { ReaderButton } from './ReaderShell';

interface ComicControlsProps {
  double: boolean;
  fit: 'width' | 'height';
  rtl: boolean;
  onDouble: (value: boolean) => void;
  onFit: (value: 'width' | 'height') => void;
  onRtl: (value: boolean) => void;
}

export function ComicControls({
  double,
  fit,
  rtl,
  onDouble,
  onFit,
  onRtl,
}: ComicControlsProps): ReactNode {
  const { t } = useTranslation();
  return (
    <>
      <ReaderButton
        icon={double ? 'two-page' : 'one-page'}
        label={double ? t('library.reader.singlePage') : t('library.reader.doublePage')}
        pressed={double}
        onClick={() => {
          onDouble(!double);
        }}
      />
      <ReaderButton
        icon={fit === 'width' ? 'fit-width' : 'fit-height'}
        label={fit === 'width' ? t('library.reader.fitHeight') : t('library.reader.fitWidth')}
        pressed={fit === 'width'}
        onClick={() => {
          onFit(fit === 'width' ? 'height' : 'width');
        }}
      />
      <ReaderButton
        icon="sync"
        label={rtl ? t('library.reader.leftToRight') : t('library.reader.rightToLeft')}
        pressed={rtl}
        onClick={() => {
          onRtl(!rtl);
        }}
      />
    </>
  );
}

interface ComicFooterProps {
  count: number;
  shown: number;
  rtl: boolean;
  onGo: (direction: Move) => void;
  onPage: (index: number) => void;
}

export function ComicFooter({ count, shown, rtl, onGo, onPage }: ComicFooterProps): ReactNode {
  const { t } = useTranslation();
  const sliderId = useId();
  const back = rtl ? 'next' : 'previous';
  const forward = rtl ? 'previous' : 'next';
  return (
    <div className={styles.footer}>
      <ReaderButton
        icon="arrow-left"
        label={t(`library.reader.${back}`)}
        onClick={() => {
          onGo(back);
        }}
      />
      <label htmlFor={sliderId} className={styles.pageLabel}>
        {t('library.reader.pageOf', { page: shown + 1, count })}
      </label>
      <input
        id={sliderId}
        type="range"
        className={styles.slider}
        min={1}
        max={Math.max(1, count)}
        value={shown + 1}
        dir={rtl ? 'rtl' : 'ltr'}
        onChange={(event) => {
          onPage(Number(event.target.value) - 1);
        }}
      />
      <ReaderButton
        icon="arrow-right"
        label={t(`library.reader.${forward}`)}
        onClick={() => {
          onGo(forward);
        }}
      />
    </div>
  );
}

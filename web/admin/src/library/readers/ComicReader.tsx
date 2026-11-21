import type { ReactNode, RefObject } from 'react';
import { useCallback, useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { cx } from '../../components/format';
import { publicationPath } from '../api';
import type { ProgressionDocument } from '../progression';
import { comicIndex, comicPosition } from '../progression';
import type { WebPages } from '../types';
import type { Move } from './comicNav';
import { keyMove, move, preloadIndices, spreadIndex, spreads, swipeMove } from './comicNav';
import styles from './reader.module.css';
import { ComicControls, ComicFooter } from './ComicControls';
import { ReaderShell } from './ReaderShell';
import { useProgressionSaver } from './useProgressionSaver';
import { usePreference } from './usePreference';

interface ComicReaderProps {
  publicationId: number;
  title: string;
  manifest: WebPages;
  initial: ProgressionDocument | null;
}

function pageUrl(publicationId: number, index: number): string {
  return publicationPath(publicationId, `/pages/${String(index)}`);
}

function useSwipe(
  target: RefObject<HTMLElement | null>,
  onMove: (dx: number, dy: number) => void,
): void {
  useEffect(() => {
    const element = target.current;
    if (element === null) {
      return undefined;
    }
    let start: { x: number; y: number } | null = null;
    const down = (event: TouchEvent): void => {
      const touch = event.touches[0];
      start =
        touch === undefined || event.touches.length > 1
          ? null
          : { x: touch.clientX, y: touch.clientY };
    };
    const up = (event: TouchEvent): void => {
      const touch = event.changedTouches[0];
      if (start !== null && touch !== undefined) {
        onMove(touch.clientX - start.x, touch.clientY - start.y);
      }
      start = null;
    };
    element.addEventListener('touchstart', down, { passive: true });
    element.addEventListener('touchend', up, { passive: true });
    return () => {
      element.removeEventListener('touchstart', down);
      element.removeEventListener('touchend', up);
    };
  }, [target, onMove]);
}

function useArrowKeys(go: (direction: Move | null) => void, rtl: boolean): void {
  useEffect(() => {
    const onKey = (event: KeyboardEvent): void => {
      if (
        event.target instanceof HTMLInputElement ||
        event.altKey ||
        event.ctrlKey ||
        event.metaKey
      ) {
        return;
      }
      const direction = keyMove(event.key, rtl);
      if (direction !== null) {
        event.preventDefault();
        go(direction);
      }
    };
    window.addEventListener('keydown', onKey);
    return () => {
      window.removeEventListener('keydown', onKey);
    };
  }, [go, rtl]);
}

function usePreload(publicationId: number, groups: number[][], page: number): void {
  const wanted = preloadIndices(groups, page).join(',');
  useEffect(() => {
    for (const index of wanted.split(',').filter((value) => value !== '')) {
      const image = new Image();
      image.decoding = 'async';
      image.src = pageUrl(publicationId, Number(index));
    }
  }, [publicationId, wanted]);
}

function useComicState(
  publicationId: number,
  manifest: WebPages,
  initial: ProgressionDocument | null,
) {
  const count = manifest.pages.length;
  const [page, setPage] = useState(() => comicIndex(initial, publicationId, count));
  const [double, setDouble] = usePreference<boolean>('comic.double', false);
  const [fit, setFit] = usePreference<'width' | 'height'>('comic.fit', 'height');
  const [rtl, setRtl] = useState(manifest.readingProgression === 'rtl');
  const stage = useRef<HTMLDivElement>(null);
  return { count, page, setPage, double, setDouble, fit, setFit, rtl, setRtl, stage };
}

function useComicReader({ publicationId, manifest, initial }: ComicReaderProps) {
  const state = useComicState(publicationId, manifest, initial);
  const { count, page, setPage, double, rtl, stage } = state;
  const save = useProgressionSaver(publicationId);
  const groups = spreads(count, double);
  const group = groups[spreadIndex(groups, page)] ?? [];
  const shown = group[group.length - 1] ?? 0;
  const go = useCallback(
    (direction: Move | null) => {
      if (direction !== null) {
        setPage((current) => move(spreads(count, double), current, direction));
      }
    },
    [count, double, setPage],
  );
  useEffect(() => {
    save(comicPosition(publicationId, shown, count));
    stage.current?.scrollTo({ top: 0 });
  }, [save, publicationId, shown, count, stage]);
  usePreload(publicationId, groups, page);
  useArrowKeys(go, rtl);
  const onSwipe = useCallback(
    (dx: number, dy: number) => {
      go(swipeMove(dx, dy, rtl));
    },
    [go, rtl],
  );
  useSwipe(stage, onSwipe);
  return { ...state, group, shown, go };
}

export function ComicReader(props: ComicReaderProps): ReactNode {
  const { publicationId, title } = props;
  const { t } = useTranslation();
  const reader = useComicReader(props);
  const { count, fit, rtl, stage, group, shown, go } = reader;
  const back = rtl ? 'next' : 'previous';
  const forward = rtl ? 'previous' : 'next';
  return (
    <ReaderShell
      publicationId={publicationId}
      title={title}
      progress={count === 0 ? 0 : (shown + 1) / count}
      controls={
        <ComicControls
          double={reader.double}
          fit={fit}
          rtl={rtl}
          onDouble={reader.setDouble}
          onFit={reader.setFit}
          onRtl={reader.setRtl}
        />
      }
    >
      <div
        ref={stage}
        className={cx(
          styles.stage,
          fit === 'width' ? styles.fitWidth : styles.fitHeight,
          rtl && styles.rtl,
        )}
      >
        <div className={styles.spread}>
          {group.map((index) => (
            <img
              key={index}
              src={pageUrl(publicationId, index)}
              alt={t('library.reader.pageAlt', { page: index + 1, count })}
              className={cx(styles.page, group.length > 1 && styles.half)}
              decoding="async"
            />
          ))}
        </div>
        <button
          type="button"
          className={cx(styles.zone, styles.zoneStart)}
          aria-label={t(`library.reader.${back}`)}
          tabIndex={-1}
          onClick={() => {
            go(back);
          }}
        />
        <button
          type="button"
          className={cx(styles.zone, styles.zoneEnd)}
          aria-label={t(`library.reader.${forward}`)}
          tabIndex={-1}
          onClick={() => {
            go(forward);
          }}
        />
      </div>
      <ComicFooter
        count={count}
        shown={shown}
        rtl={rtl}
        onGo={go}
        onPage={(index) => {
          reader.setPage(index);
        }}
      />
    </ReaderShell>
  );
}

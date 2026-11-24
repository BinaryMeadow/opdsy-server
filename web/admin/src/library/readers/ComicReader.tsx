import type { ReactNode, RefObject } from 'react';
import { useCallback, useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { cx } from '../../components/format';
import { Icon } from '../../components/Icon';
import { AnnotationList } from '../annotations/AnnotationPanels';
import { usePageBookmarks } from '../annotations/usePageBookmarks';
import { publicationPath } from '../api';
import type { ProgressionDocument } from '../progression';
import { comicIndex, comicPosition, pdfPosition } from '../progression';
import type { WebPages } from '../types';
import type { Move } from './comicNav';
import { keyMove, move, preloadIndices, spreadIndex, spreads, swipeMove } from './comicNav';
import styles from './reader.module.css';
import { ComicControls, ComicFooter } from './ComicControls';
import { PageBookmarkButtons } from './PageBookmarkButtons';
import { PageSeeker } from './PageSeeker';
import { isNavigationKeyIgnored } from './readerEvents';
import { ReaderButton, ReaderShell } from './ReaderShell';
import { useProgressionSaver } from './useProgressionSaver';
import { oneOf, usePreference } from './usePreference';

interface ComicReaderProps {
  publicationId: number;
  identifier: string;
  title: string;
  manifest: WebPages;
  initial: ProgressionDocument | null;
  original?: string;
}

const PDF = 'application/pdf';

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
      if (isNavigationKeyIgnored(event)) {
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
  const prefix = manifest.mediaType === PDF ? 'pdf' : 'comic';
  const [page, setPage] = useState(() => comicIndex(initial, publicationId, count));
  const [double, setDouble] = usePreference<boolean>(`${prefix}.double`, false);
  const [fit, setFit] = usePreference<'width' | 'height'>(
    `${prefix}.fit`,
    'height',
    oneOf(['width', 'height']),
  );
  const [seeker, setSeeker] = usePreference<boolean>(`${prefix}.seeker`, true);
  const [rtl, setRtl] = useState(manifest.readingProgression === 'rtl');
  const stage = useRef<HTMLDivElement>(null);
  const frame = useRef<HTMLDivElement>(null);
  return {
    count,
    page,
    setPage,
    double,
    setDouble,
    fit,
    setFit,
    seeker,
    setSeeker,
    rtl,
    setRtl,
    stage,
    frame,
  };
}

function useComicReader({ publicationId, manifest, initial }: ComicReaderProps) {
  const state = useComicState(publicationId, manifest, initial);
  const { count, page, setPage, double, rtl, stage, frame } = state;
  const save = useProgressionSaver(publicationId);
  const groups = spreads(count, double);
  const current = spreadIndex(groups, page);
  const group = groups[current] ?? [];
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
    save(
      manifest.mediaType === PDF
        ? pdfPosition(shown + 1, count)
        : comicPosition(publicationId, shown, count),
    );
    stage.current?.scrollTo({ top: 0 });
  }, [save, manifest.mediaType, publicationId, shown, count, stage]);
  usePreload(publicationId, groups, page);
  useArrowKeys(go, rtl);
  const onSwipe = useCallback(
    (dx: number, dy: number) => {
      go(swipeMove(dx, dy, rtl));
    },
    [go, rtl],
  );
  useSwipe(frame, onSwipe);
  return { ...state, groups, current, group, shown, go };
}

export function ComicReader(props: ComicReaderProps): ReactNode {
  const { publicationId, title, original } = props;
  const { t } = useTranslation();
  const reader = useComicReader(props);
  const { count, fit, rtl, stage, frame, group, shown, go } = reader;
  const bookmarks = usePageBookmarks({
    publicationId,
    identifier: props.identifier,
    pages: group,
    count,
  });
  const back = rtl ? 'next' : 'previous';
  const forward = rtl ? 'previous' : 'next';
  return (
    <ReaderShell
      publicationId={publicationId}
      title={title}
      progress={count === 0 ? 0 : (shown + 1) / count}
      controls={
        <>
          <PageBookmarkButtons
            bookmarked={bookmarks.bookmarked}
            listOpen={bookmarks.listOpen}
            onToggle={bookmarks.toggle}
            onToggleList={() => {
              bookmarks.setListOpen(!bookmarks.listOpen);
            }}
          />
          <ComicControls
            double={reader.double}
            fit={fit}
            rtl={rtl}
            onDouble={reader.setDouble}
            onFit={reader.setFit}
            onRtl={reader.setRtl}
          />
          <ReaderButton
            icon="grid"
            label={reader.seeker ? t('library.reader.hideSeeker') : t('library.reader.showSeeker')}
            pressed={reader.seeker}
            onClick={() => {
              reader.setSeeker(!reader.seeker);
            }}
          />
          {original === undefined ? null : (
            <a
              className={styles.tool}
              href={original}
              aria-label={t('library.reader.openOriginal')}
              title={t('library.reader.openOriginal')}
            >
              <Icon name="open" size={20} />
            </a>
          )}
        </>
      }
    >
      <div ref={frame} className={styles.stageFrame}>
        {bookmarks.listOpen ? (
          <AnnotationList
            annotations={bookmarks.annotations}
            paged
            onChoose={(annotation) => {
              bookmarks.setListOpen(false);
              if (annotation.page !== null) {
                reader.setPage(Math.min(annotation.page, Math.max(0, count - 1)));
              }
            }}
            onClose={() => {
              bookmarks.setListOpen(false);
            }}
          />
        ) : null}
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
      {reader.seeker ? (
        <PageSeeker
          publicationId={publicationId}
          groups={reader.groups}
          current={reader.current}
          rtl={rtl}
          onSelect={reader.setPage}
        />
      ) : null}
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

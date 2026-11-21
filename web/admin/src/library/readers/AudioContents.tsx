import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { cx, formatDuration } from '../../components/format';
import type { WebAudiobook } from '../types';
import styles from './reader.module.css';

interface AudioContentsProps {
  book: WebAudiobook;
  current: number;
  absolute: number;
  onChoose: (track: number, time: number, play: boolean) => void;
}

function trackAt(book: WebAudiobook, absolute: number): number {
  const index = book.tracks.findIndex((track) => absolute < track.start + track.duration);
  return index < 0 ? Math.max(0, book.tracks.length - 1) : index;
}

export function AudioContents({
  book,
  current,
  absolute,
  onChoose,
}: AudioContentsProps): ReactNode {
  const { t } = useTranslation();
  if (book.chapters.length > 1) {
    const active = book.chapters.reduce(
      (found, chapter, index) => (chapter.start <= absolute + 0.5 ? index : found),
      0,
    );
    return (
      <ol className={styles.tracks} aria-label={t('library.reader.chapters')}>
        {book.chapters.map((chapter, index) => (
          <li key={`${String(chapter.start)}-${String(index)}`}>
            <button
              type="button"
              className={cx(styles.trackButton, index === active && styles.trackActive)}
              aria-current={index === active ? 'true' : undefined}
              onClick={() => {
                const track = trackAt(book, chapter.start);
                onChoose(track, chapter.start - (book.tracks[track]?.start ?? 0), true);
              }}
            >
              <span>{chapter.title}</span>
              <span className={styles.trackTime}>{formatDuration(chapter.start)}</span>
            </button>
          </li>
        ))}
      </ol>
    );
  }
  if (book.tracks.length <= 1) {
    return null;
  }
  return (
    <ol className={styles.tracks} aria-label={t('library.reader.tracks')}>
      {book.tracks.map((item, index) => (
        <li key={item.fileId}>
          <button
            type="button"
            className={cx(styles.trackButton, index === current && styles.trackActive)}
            aria-current={index === current ? 'true' : undefined}
            onClick={() => {
              onChoose(index, 0, true);
            }}
          >
            <span>
              {item.title ??
                t('library.reader.track', { number: index + 1, count: book.tracks.length })}
            </span>
            <span className={styles.trackTime}>{formatDuration(item.duration)}</span>
          </button>
        </li>
      ))}
    </ol>
  );
}

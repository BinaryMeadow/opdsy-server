import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { cx, formatDuration } from '../../components/format';
import type { WebAudiobook } from '../types';
import styles from './audio.module.css';
import { chapterAt, trackAt } from './audioSegments';
import { Equaliser } from './Equaliser';

interface AudioContentsProps {
  book: WebAudiobook;
  current: number;
  absolute: number;
  playing: boolean;
  onChoose: (track: number, time: number, play: boolean) => void;
}

interface Entry {
  key: string;
  title: string;
  time: number;
  choose: () => void;
}

interface EntryListProps {
  label: string;
  entries: Entry[];
  active: number;
  playing: boolean;
}

function EntryList({ label, entries, active, playing }: EntryListProps): ReactNode {
  return (
    <section className={styles.panel} aria-label={label}>
      <header className={styles.panelHeader}>
        <h2>{label}</h2>
        <span className={styles.count}>{entries.length}</span>
      </header>
      <ol className={styles.list}>
        {entries.map((entry, index) => (
          <li key={entry.key}>
            <button
              type="button"
              className={cx(styles.entry, index === active && styles.entryActive)}
              aria-current={index === active ? 'true' : undefined}
              onClick={entry.choose}
            >
              <span className={styles.entryIndex}>
                {index === active ? <Equaliser active={playing} /> : index + 1}
              </span>
              <span className={styles.entryTitle}>{entry.title}</span>
              <span className={styles.entryTime}>{formatDuration(entry.time)}</span>
            </button>
          </li>
        ))}
      </ol>
    </section>
  );
}

export function AudioContents({
  book,
  current,
  absolute,
  playing,
  onChoose,
}: AudioContentsProps): ReactNode {
  const { t } = useTranslation();
  if (book.chapters.length > 1) {
    const entries = book.chapters.map((chapter, index) => ({
      key: `${String(chapter.start)}-${String(index)}`,
      title: chapter.title,
      time: chapter.start,
      choose: () => {
        const track = trackAt(book, chapter.start);
        onChoose(track, chapter.start - (book.tracks[track]?.start ?? 0), true);
      },
    }));
    return (
      <EntryList
        label={t('library.reader.chapters')}
        entries={entries}
        active={chapterAt(book, absolute)}
        playing={playing}
      />
    );
  }
  if (book.tracks.length <= 1) {
    return null;
  }
  const entries = book.tracks.map((item, index) => ({
    key: String(item.fileId),
    title:
      item.title ?? t('library.reader.track', { number: index + 1, count: book.tracks.length }),
    time: item.duration,
    choose: () => {
      onChoose(index, 0, true);
    },
  }));
  return (
    <EntryList
      label={t('library.reader.tracks')}
      entries={entries}
      active={current}
      playing={playing}
    />
  );
}

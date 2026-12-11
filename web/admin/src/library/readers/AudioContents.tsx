import type { ReactNode } from 'react';
import { useCallback, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Icon } from '../../components/Icon';
import { cx, formatDuration } from '../../components/format';
import type { WebAudiobook } from '../types';
import styles from './audio.module.css';
import { chapterAt, trackAt } from './audioSegments';
import { Equaliser } from './Equaliser';
import reader from './reader.module.css';
import { ReaderButton } from './ReaderShell';
import { useEscape, useReturnFocus } from './useEscape';

interface AudioContentsProps {
  book: WebAudiobook;
  current: number;
  absolute: number;
  playing: boolean;
  onChoose: (track: number, time: number, play: boolean) => void;
  onClose: () => void;
}

interface Entry {
  key: string;
  title: string;
  time: number;
  choose: () => void;
}

interface Listing {
  label: string;
  close: string;
  entries: Entry[];
  active: number;
}

export function useAudioDrawer(props: Omit<AudioContentsProps, 'onClose'>): {
  toggle: ReactNode;
  panel: ReactNode;
} {
  const { book } = props;
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const close = useCallback(() => {
    setOpen(false);
  }, []);
  const listed = book.chapters.length > 1 || book.tracks.length > 1;
  const toggle = listed ? (
    <ReaderButton
      icon="list"
      label={book.chapters.length > 1 ? t('library.reader.chapters') : t('library.reader.tracks')}
      pressed={open}
      onClick={() => {
        setOpen(!open);
      }}
    />
  ) : null;
  return { toggle, panel: open && listed ? <AudioContents {...props} onClose={close} /> : null };
}

function useAudioListing({
  book,
  current,
  absolute,
  onChoose,
}: Pick<AudioContentsProps, 'book' | 'current' | 'absolute' | 'onChoose'>): Listing {
  const { t } = useTranslation();
  if (book.chapters.length > 1) {
    return {
      label: t('library.reader.chapters'),
      close: t('library.reader.closeChapters'),
      active: chapterAt(book, absolute),
      entries: book.chapters.map((chapter, index) => ({
        key: `${String(chapter.start)}-${String(index)}`,
        title: chapter.title,
        time: chapter.start,
        choose: () => {
          const track = trackAt(book, chapter.start);
          onChoose(track, chapter.start - (book.tracks[track]?.start ?? 0), true);
        },
      })),
    };
  }
  return {
    label: t('library.reader.tracks'),
    close: t('library.reader.closeTracks'),
    active: current,
    entries: book.tracks.map((item, index) => ({
      key: String(item.fileId),
      title:
        item.title ?? t('library.reader.track', { number: index + 1, count: book.tracks.length }),
      time: item.duration,
      choose: () => {
        onChoose(index, 0, true);
      },
    })),
  };
}

function AudioContents(props: AudioContentsProps): ReactNode {
  const { playing, onClose } = props;
  const { label, close, entries, active } = useAudioListing(props);
  const panel = useRef<HTMLElement>(null);
  const focusCurrent = useCallback(() => {
    const current =
      panel.current?.querySelector<HTMLElement>('[aria-current="true"]') ??
      panel.current?.querySelector<HTMLElement>('button');
    current?.focus();
  }, []);
  useReturnFocus();
  useEscape(onClose, focusCurrent);
  return (
    <nav ref={panel} className={reader.toc} aria-label={label}>
      <div className={reader.tocHeader}>
        <h2 className={styles.drawerTitle}>
          {label}
          <span className={styles.count}>{entries.length}</span>
        </h2>
        <button type="button" className={reader.tool} aria-label={close} onClick={onClose}>
          <Icon name="close" size={18} />
        </button>
      </div>
      <ol className={styles.list}>
        {entries.map((entry, index) => (
          <li key={entry.key}>
            <button
              type="button"
              className={cx(styles.entry, index === active && styles.entryActive)}
              aria-current={index === active ? 'true' : undefined}
              onClick={() => {
                entry.choose();
                onClose();
              }}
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
    </nav>
  );
}

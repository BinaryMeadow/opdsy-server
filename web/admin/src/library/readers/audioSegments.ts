import type { WebAudiobook } from '../types';

export interface AudioSegment {
  index: number;
  title: string | null;
  start: number;
  end: number;
}

export function trackAt(book: WebAudiobook, absolute: number): number {
  const index = book.tracks.findIndex((track) => absolute < track.start + track.duration);
  return index < 0 ? Math.max(0, book.tracks.length - 1) : index;
}

export function chapterAt(book: WebAudiobook, absolute: number): number {
  return book.chapters.reduce(
    (found, chapter, index) => (chapter.start <= absolute + 0.5 ? index : found),
    0,
  );
}

export function segmentAt(book: WebAudiobook, current: number, absolute: number): AudioSegment {
  if (book.chapters.length > 1) {
    const index = chapterAt(book, absolute);
    const chapter = book.chapters[index];
    const start = chapter?.start ?? 0;
    return {
      index,
      title: chapter?.title ?? null,
      start,
      end: book.chapters[index + 1]?.start ?? book.duration,
    };
  }
  const track = book.tracks[current];
  const start = track?.start ?? 0;
  return {
    index: current,
    title: track?.title ?? null,
    start,
    end: start + (track?.duration ?? 0),
  };
}

export function chapterStep(book: WebAudiobook, absolute: number, delta: number): number | null {
  if (book.chapters.length < 2) {
    return null;
  }
  const index = Math.min(Math.max(chapterAt(book, absolute) + delta, 0), book.chapters.length - 1);
  return book.chapters[index]?.start ?? null;
}

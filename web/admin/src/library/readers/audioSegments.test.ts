import { describe, expect, it } from 'vitest';
import type { WebAudiobook } from '../types';
import { chapterStep } from './audioSegments';

const track = { index: 0, fileId: 1, title: null, start: 0, duration: 900, mediaType: 'audio/mp4' };

function book(chapters: WebAudiobook['chapters']): WebAudiobook {
  return { duration: 900, tracks: [track], chapters };
}

describe('chapterStep', () => {
  const chaptered = book([
    { title: 'One', start: 0 },
    { title: 'Two', start: 300 },
    { title: 'Three', start: 600 },
  ]);

  it('moves to the next and previous chapter within a single file', () => {
    expect(chapterStep(chaptered, 400, 1)).toBe(600);
    expect(chapterStep(chaptered, 400, -1)).toBe(0);
  });

  it('stays within the first and last chapter', () => {
    expect(chapterStep(chaptered, 700, 1)).toBe(600);
    expect(chapterStep(chaptered, 10, -1)).toBe(0);
  });

  it('leaves books without chapters to track stepping', () => {
    expect(chapterStep(book([]), 400, 1)).toBeNull();
  });
});

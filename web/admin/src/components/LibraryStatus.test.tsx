import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeAll, describe, expect, it } from 'vitest';
import { initialiseI18n } from '../i18n';
import type { LibraryScanProgress, LibrarySummary } from '../api/types';
import { LibraryStatus } from './LibraryStatus';

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

const host = document.createElement('div');
document.body.append(host);
const root = createRoot(host);

beforeAll(() => initialiseI18n('en-GB'));

afterEach(() => {
  void act(() => {
    root.render(null);
  });
});

const scanning = (progress: Partial<LibraryScanProgress>): LibrarySummary =>
  ({
    isOffline: false,
    scanning: true,
    queued: false,
    progress: {
      phase: 'Reading',
      processed: 412,
      total: 1510,
      totalIsExact: true,
      failed: 0,
      startedAt: '2026-11-23T10:00:00Z',
      secondsRemaining: null,
      ...progress,
    },
  }) as LibrarySummary;

function render(library: LibrarySummary): string | null | undefined {
  void act(() => {
    root.render(<LibraryStatus library={library} />);
  });
  return host.querySelector('[data-testid="library-scan-progress"]')?.textContent;
}

describe('LibraryStatus', () => {
  it('shows how many files have been read and the time left', () => {
    expect(render(scanning({ secondsRemaining: 150 }))).toBe(
      '412 of 1,510 files, about 3 minutes left',
    );
    expect(host.querySelector('progress')?.value).toBe(412);
  });

  it('marks the total as an estimate until every file has been found', () => {
    expect(render(scanning({ totalIsExact: false, secondsRemaining: 30 }))).toBe(
      '412 of about 1,510 files, less than a minute left',
    );
  });

  it('gives hours and minutes for long scans', () => {
    expect(render(scanning({ secondsRemaining: 2 * 3600 + 15 * 60 }))).toBe(
      '412 of 1,510 files, about 2 h 15 min left',
    );
  });

  it('shows an indeterminate bar while the scan finishes', () => {
    expect(render(scanning({ phase: 'Finishing' }))).toBe('Finishing up');
    expect(host.querySelector('progress')?.hasAttribute('value')).toBe(false);
  });
});

import { describe, expect, it } from 'vitest';
import { moveItem } from './collectionOrder';
import { intervalLabelKey, intervalOptions } from './scanIntervals';
import type { QueueItem } from './uploadQueue';
import { isManaged, summarise } from './uploadQueue';

function queued(state: QueueItem['state'], result: QueueItem['result'] = null): QueueItem {
  return { id: 1, file: new File([], 'a.epub'), progress: 1, state, result, error: null };
}

describe('collection ordering', () => {
  it('moves an item and ignores out of range moves', () => {
    expect(moveItem(['a', 'b', 'c'], 0, 2)).toEqual(['b', 'c', 'a']);
    expect(moveItem(['a', 'b', 'c'], 2, 0)).toEqual(['c', 'a', 'b']);
    expect(moveItem(['a', 'b'], 1, 5)).toEqual(['a', 'b']);
  });
});

describe('scan intervals', () => {
  it('labels presets and keeps a configured custom value before never', () => {
    expect(intervalLabelKey('06:00:00')).toBe('settings.scanning.intervals.sixHours');
    expect(intervalLabelKey('02:00:00')).toBe('settings.scanning.intervals.custom');
    const options = intervalOptions('02:00:00', '06:00:00');
    expect(options.filter((value) => value === '06:00:00')).toHaveLength(1);
    expect(options.slice(-2)).toEqual(['02:00:00', 'never']);
  });
});

describe('upload queue', () => {
  it('only treats libraries with a template and incoming directory as managed', () => {
    expect(isManaged({ mode: 'Managed', template: '{Author}', incoming: 'in' })).toBe(true);
    expect(isManaged({ mode: 'Filesystem', template: '{Author}', incoming: 'in' })).toBe(false);
    expect(isManaged({ mode: 'Managed', template: null, incoming: 'in' })).toBe(false);
  });

  it('counts server outcomes and transport failures', () => {
    const result = (state: 'Imported' | 'Pending' | 'Rejected') => ({
      fileName: 'a.epub',
      state,
      storedAs: null,
      target: null,
      error: null,
    });
    const counts = summarise([
      queued('done', result('Imported')),
      queued('done', result('Rejected')),
      queued('failed'),
      queued('uploading'),
    ]);
    expect(counts).toEqual({ Imported: 1, Pending: 0, Rejected: 1, failed: 1 });
  });
});

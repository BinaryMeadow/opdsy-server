import { describe, expect, it } from 'vitest';
import { expiredBackups, maxAgeChoices } from './backupRetention';

const backup = (createdAt: string) => ({ name: createdAt, length: 1, createdAt });

describe('backup retention', () => {
  it('lists backups older than the limit but never the newest', () => {
    const now = Date.parse('2026-12-11T12:00:00Z');
    const backups = [
      backup('2026-12-01T00:00:00Z'),
      backup('2026-11-20T00:00:00Z'),
      backup('2026-01-01T00:00:00Z'),
    ];

    expect(expiredBackups(backups, 30, now).map((b) => b.name)).toEqual(['2026-01-01T00:00:00Z']);
    expect(expiredBackups(backups, 1, now).map((b) => b.name)).toEqual([
      '2026-11-20T00:00:00Z',
      '2026-01-01T00:00:00Z',
    ]);
  });

  it('keeps a stored value that is not a preset', () => {
    expect(maxAgeChoices(45)).toEqual([7, 14, 30, 45, 90, 180, 365]);
    expect(maxAgeChoices(30)).toEqual([7, 14, 30, 90, 180, 365]);
  });
});

import type { BackupSummary } from '../api/types';

const DAY_MS = 86_400_000;

export const MAX_AGE_PRESETS: readonly { days: number; key: string }[] = [
  { days: 7, key: 'data.backups.maxAge.week' },
  { days: 14, key: 'data.backups.maxAge.twoWeeks' },
  { days: 30, key: 'data.backups.maxAge.month' },
  { days: 90, key: 'data.backups.maxAge.threeMonths' },
  { days: 180, key: 'data.backups.maxAge.sixMonths' },
  { days: 365, key: 'data.backups.maxAge.year' },
];

export function maxAgeChoices(current: number | null): number[] {
  const days = MAX_AGE_PRESETS.map((preset) => preset.days);
  if (current !== null && !days.includes(current)) {
    days.push(current);
    days.sort((a, b) => a - b);
  }
  return days;
}

// Mirrors the server: backups are listed newest first and the newest is never removed.
export function expiredBackups(
  backups: readonly BackupSummary[],
  maxAgeDays: number,
  now: number = Date.now(),
): BackupSummary[] {
  const cutoff = now - maxAgeDays * DAY_MS;
  return backups.slice(1).filter((backup) => Date.parse(backup.createdAt) < cutoff);
}

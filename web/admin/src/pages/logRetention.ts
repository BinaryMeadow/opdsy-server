export const AUDIT_AGE_PRESETS: readonly { days: number; key: string }[] = [
  { days: 7, key: 'audit.retention.week' },
  { days: 14, key: 'audit.retention.twoWeeks' },
  { days: 30, key: 'audit.retention.month' },
  { days: 90, key: 'audit.retention.threeMonths' },
  { days: 180, key: 'audit.retention.sixMonths' },
  { days: 365, key: 'audit.retention.year' },
  { days: 730, key: 'audit.retention.twoYears' },
  { days: 1825, key: 'audit.retention.fiveYears' },
  { days: 3650, key: 'audit.retention.tenYears' },
];

export const LOG_SIZE_PRESETS: readonly number[] = [500, 1000, 2000, 5000, 10_000];

// Keeps a stored value that is not one of the presets selectable.
export function withCurrent(presets: readonly number[], current: number | null): number[] {
  const values = [...presets];
  if (current !== null && !values.includes(current)) {
    values.push(current);
    values.sort((a, b) => a - b);
  }
  return values;
}

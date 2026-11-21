const PRESETS: Record<string, string> = {
  '01:00:00': 'settings.scanning.intervals.hour',
  '03:00:00': 'settings.scanning.intervals.threeHours',
  '06:00:00': 'settings.scanning.intervals.sixHours',
  '12:00:00': 'settings.scanning.intervals.twelveHours',
  '1.00:00:00': 'settings.scanning.intervals.daily',
  '7.00:00:00': 'settings.scanning.intervals.weekly',
  never: 'settings.scanning.intervals.never',
};

export function intervalLabelKey(value: string): string {
  return PRESETS[value] ?? 'settings.scanning.intervals.custom';
}

export function intervalOptions(...extra: string[]): string[] {
  const values = Object.keys(PRESETS);
  for (const value of extra) {
    if (!values.includes(value)) {
      values.splice(values.length - 1, 0, value);
    }
  }
  return values;
}

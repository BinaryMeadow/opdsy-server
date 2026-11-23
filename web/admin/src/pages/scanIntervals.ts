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

const INCOMING_PRESETS: Record<string, string> = {
  '00:00:10': 'settings.scanning.incomingIntervals.tenSeconds',
  '00:00:30': 'settings.scanning.incomingIntervals.thirtySeconds',
  '00:01:00': 'settings.scanning.incomingIntervals.minute',
  '00:05:00': 'settings.scanning.incomingIntervals.fiveMinutes',
  '00:15:00': 'settings.scanning.incomingIntervals.fifteenMinutes',
  '01:00:00': 'settings.scanning.incomingIntervals.hour',
};

export function incomingLabelKey(value: string): string {
  return INCOMING_PRESETS[value] ?? 'settings.scanning.intervals.custom';
}

export function incomingOptions(...extra: string[]): string[] {
  const values = Object.keys(INCOMING_PRESETS);
  for (const value of extra) {
    if (!values.includes(value)) {
      values.push(value);
    }
  }
  return values;
}

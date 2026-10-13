import { describe, expect, it } from 'vitest';
import { backupPath, exportPath, progressPath } from './operations';

describe('operations paths', () => {
  it('encodes backup names so they stay inside the backups route', () => {
    expect(backupPath('opdsy-20260101T000000Z.db')).toBe(
      '/api/admin/backups/opdsy-20260101T000000Z.db',
    );
    expect(backupPath('../opdsy.db')).toBe('/api/admin/backups/..%2Fopdsy.db');
  });

  it('builds the export and progress paths', () => {
    expect(exportPath).toBe('/api/admin/export');
    expect(progressPath(42)).toBe('/api/admin/users/42/progress');
  });
});

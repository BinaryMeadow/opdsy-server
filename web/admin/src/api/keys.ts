export const keys = {
  libraries: ['libraries'] as const,
  scans: ['scans'] as const,
  update: ['update'] as const,
  settings: ['settings'] as const,
  health: ['health'] as const,
  users: ['users'] as const,
  appPasswords: (userId: number) => ['users', userId, 'app-passwords'] as const,
  userLibraryAccess: (userId: number) => ['users', userId, 'library-access'] as const,
  access: (libraryId: number) => ['libraries', libraryId, 'access'] as const,
  publications: (query: string, libraryId: number | null, skip: number) =>
    ['publications', query, libraryId, skip] as const,
  publication: (id: number) => ['publication', id] as const,
  history: (id: number) => ['publication', id, 'history'] as const,
  files: (state: string, skip: number) => ['files', state, skip] as const,
  logs: (level: string) => ['logs', level] as const,
  audit: ['audit'] as const,
  backups: ['backups'] as const,
};

import type { BookRating, MetadataOverride } from './override';

export type Role = 'admin' | 'reader';
export type OrganisationMode = 'Filesystem' | 'Managed' | 'Hybrid';
export type LibraryKind = 'Mixed' | 'Books' | 'Comics' | 'Audiobooks' | 'Pdfs';

export interface Session {
  authenticated: boolean;
  userName: string | null;
  role: string | null;
  setupRequired: boolean;
  webLibrary: boolean;
  displayName?: string | null;
  avatar?: string | null;
}

export interface HybridRule {
  directory: string | null;
  field: string | null;
  value: string | null;
  groupBy: string | null;
  flatten: boolean;
}

export interface LibrarySummary {
  id: number;
  name: string;
  rootPath: string;
  path: string | null;
  include: string[];
  exclude: string[];
  kind: LibraryKind;
  mode: OrganisationMode;
  template: string | null;
  fallbackTemplates: string[];
  rules: HybridRule[];
  incoming: string | null;
  incomingPath: string | null;
  skipSubfolderMatching: boolean;
  excludeFromAuthors: boolean;
  editable: boolean;
  isOffline: boolean;
  offlineReason?: 'missing' | 'unreadable' | 'empty' | null;
  restricted: boolean;
  allowAnonymous: boolean;
  scanning: boolean;
  queued: boolean;
  counts: { publications: number; files: number; missing: number; failed: number };
  lastScan: ScanSummary | null;
  opds: { v2: string; v1: string };
  progress?: LibraryScanProgress | null;
}

export interface LibraryScanProgress {
  phase: 'Reading' | 'Finishing';
  processed: number;
  total: number;
  totalIsExact: boolean;
  failed: number;
  startedAt: string;
  secondsRemaining: number | null;
}

export interface LibraryRequest {
  name: string;
  path: string | null;
  include: string[];
  exclude: string[];
  kind: LibraryKind;
  mode: OrganisationMode;
  template: string | null;
  fallbackTemplates: string[];
  rules: HybridRule[];
  incoming: string | null;
  skipSubfolderMatching: boolean;
  excludeFromAuthors: boolean;
}

interface ScanSummary {
  id: number;
  startedAt: string;
  completedAt: string | null;
  filesProcessed: number;
  filesFailed: number;
}

export interface ScanHistoryItem extends ScanSummary {
  libraryId: number;
  libraryName: string;
}

export interface ScanStatus {
  running: number | null;
  queued: number[];
  history: ScanHistoryItem[];
}

export interface Paged<T> {
  total: number;
  skip: number;
  take: number;
  items: T[];
}

export interface PublicationListItem {
  id: number;
  title: string;
  authors: string | null;
  language: string | null;
  modified: string;
  unavailable: boolean;
  hasOverride: boolean;
  files: number;
  hasSuggestion: boolean;
}

export type FileState = 'missing' | 'unindexed' | 'stale';

export interface FileListItem {
  id: number;
  libraryId: number;
  libraryName: string;
  relativePath: string;
  mediaType: string;
  length: number;
  isMissing: boolean;
  missingSince: string | null;
  scanError: string | null;
  publicationId: number | null;
  publicationTitle: string | null;
  state: string;
}

interface Contributor {
  name: string;
  role: string;
}

export interface BookMetadata {
  title: string | null;
  sortTitle: string | null;
  subtitle: string | null;
  contributors: Contributor[];
  language: string | null;
  publisher: string | null;
  description: string | null;
  published: string | null;
  series: { name: string; position: number | null } | null;
  subjects: { name: string }[];
  rating?: BookRating | null;
}

export interface PublicationDetail {
  id: number;
  identifier: string;
  title: string;
  added: string;
  modified: string;
  unavailableSince: string | null;
  hasCover: boolean;
  customCover: boolean;
  files: {
    id: number;
    libraryId: number;
    relativePath: string;
    mediaType: string;
    length: number;
    isMissing: boolean;
    scanError: string | null;
  }[];
  metadata: { extracted: BookMetadata; override: MetadataOverride | null; effective: BookMetadata };
  canDelete: boolean;
  match?: { provider: string; providerName: string; matchedAt: string | null } | null;
}

export interface MetadataEdit {
  id: number;
  kind: string;
  override: MetadataOverride | null;
  restoredFromId: number | null;
  editedBy: string | null;
  editedAt: string;
}

export interface OrganisationPreview {
  libraryId: number;
  mode: OrganisationMode;
  publications: number;
  changed: number;
  folderCount: number;
  truncated: boolean;
  folders: { path: string; count: number }[];
  files: {
    publicationId: number;
    path: string;
    currentFolder: string | null;
    proposedFolder: string;
  }[];
}

export interface UserSummary {
  id: number;
  userName: string;
  role: Role;
  isDisabled: boolean;
  createdAt: string;
  limitedLibraryAccess: boolean;
  displayName?: string | null;
  hasPassword?: boolean;
  avatar?: string | null;
}

export interface AppPasswordSummary {
  id: number;
  name: string;
  createdAt: string;
  lastUsedAt: string | null;
  revokedAt: string | null;
}

export interface CreatedAppPassword {
  appPassword: AppPasswordSummary;
  password: string;
}

export interface UserLibraryAccessItem {
  libraryId: number;
  name: string;
  restricted: boolean;
  allowAnonymous: boolean;
  granted: boolean;
  hasAccess: boolean;
}

export interface UserLibraryAccess {
  userId: number;
  userName: string;
  isAdmin: boolean;
  limited: boolean;
  libraries: UserLibraryAccessItem[];
}

export interface LibraryAccess {
  libraryId: number;
  name: string;
  restricted: boolean;
  allowAnonymous: boolean;
  userIds: number[];
}

export interface AuditItem {
  id: number;
  occurredAt: string;
  type: string;
  userId: number | null;
  userName: string | null;
  remoteAddress: string | null;
  detail: string | null;
}

export interface Health {
  status: string;
  database: boolean;
  libraries: { id: number; name: string; rootPath: string; mounted: boolean }[];
  disk: { path: string; freeBytes: number | null; totalBytes: number | null };
  version: string;
  startedAt: string;
  uptimeSeconds: number;
}

export interface LogItem {
  id: number;
  timestamp: string;
  level: string;
  category: string | null;
  message: string;
  exception: string | null;
}

export interface UpdateStatus {
  enabled: boolean;
  configurationAllows: boolean;
  currentVersion: string;
  latestVersion: string | null;
  updateAvailable: boolean;
  upgradeCommand: string | null;
  releaseUrl: string | null;
  checkedAt: string | null;
  checkFailed: boolean;
}

export interface BackupSummary {
  name: string;
  length: number;
  createdAt: string;
}

export interface BackupStatus {
  enabled: boolean;
  retention: number;
  interval: string;
  nextBackupAt: string | null;
  backups: BackupSummary[];
  maxAgeDays: number | null;
}

export interface AuditRetentionStatus {
  maxAgeDays: number | null;
  defaultDays: number;
  effectiveDays: number;
}

export interface LogRetentionStatus {
  capacity: number | null;
  defaultCapacity: number;
  effectiveCapacity: number;
}

export interface ImportSummary {
  usersImported: number;
  usersSkipped: string[];
  librariesImported: number;
  settingsImported: number;
  metadataImported: number;
  progressImported: number;
  favouritesImported: number;
  annotationsImported: number;
  pending: number;
  warnings: string[];
}

export type PublicationStatusFilter = '' | 'suggested' | 'edited' | 'not-edited' | 'unavailable';

export type PublicationSort = '' | 'title-desc' | 'author' | 'added' | 'modified';

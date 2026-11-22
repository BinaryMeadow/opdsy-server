import type { LibraryKind } from '../api/types';
import type { IconName } from './Icon';

export type Area = 'admin' | 'library';

export interface NavItem {
  to: string;
  key: string;
  icon: IconName;
  label?: string;
  query?: Readonly<Record<string, string | null>>;
  end?: boolean;
  external?: boolean;
}

export interface NavLibrary {
  id: number;
  name: string;
  kind?: LibraryKind;
}

const KIND_ICONS: Readonly<Record<LibraryKind, IconName>> = {
  Mixed: 'kind-mixed',
  Books: 'kind-books',
  Comics: 'kind-comics',
  Audiobooks: 'kind-audiobooks',
  Pdfs: 'kind-pdfs',
};

export function libraryKindIcon(kind: LibraryKind | undefined): IconName {
  return KIND_ICONS[kind ?? 'Mixed'];
}

export interface NavGroup {
  key: string;
  items: readonly NavItem[];
}

const ADMIN_GROUPS: readonly NavGroup[] = [
  {
    key: 'nav.groups.overview',
    items: [{ to: '/', key: 'nav.dashboard', icon: 'home', end: true }],
  },
  {
    key: 'nav.groups.catalogue',
    items: [
      { to: '/libraries', key: 'nav.libraries', icon: 'library' },
      { to: '/publications', key: 'nav.publications', icon: 'publications' },
      { to: '/collections', key: 'nav.collections', icon: 'collection' },
      { to: '/uploads', key: 'nav.uploads', icon: 'upload' },
      { to: '/duplicates', key: 'nav.duplicates', icon: 'duplicate' },
      { to: '/metadata', key: 'nav.metadata', icon: 'sparkle' },
      { to: '/organisation', key: 'nav.organisation', icon: 'organisation' },
      { to: '/scans', key: 'nav.scans', icon: 'radar' },
    ],
  },
  {
    key: 'nav.groups.people',
    items: [{ to: '/users', key: 'nav.users', icon: 'users' }],
  },
  {
    key: 'nav.groups.server',
    items: [
      { to: '/health', key: 'nav.health', icon: 'pulse' },
      { to: '/logs', key: 'nav.logs', icon: 'logs' },
      { to: '/data', key: 'nav.data', icon: 'database' },
      { to: '/settings', key: 'nav.settings', icon: 'settings' },
      { to: '/about', key: 'nav.about', icon: 'info' },
    ],
  },
];

const LIBRARY_GROUP: NavGroup = {
  key: 'nav.groups.reading',
  items: [
    { to: '/', key: 'nav.home', icon: 'home', end: true },
    { to: '/collections', key: 'nav.collections', icon: 'collection' },
  ],
};

function librariesGroup(libraries: readonly NavLibrary[]): NavGroup[] {
  if (libraries.length === 0) {
    return [];
  }
  return [
    {
      key: 'nav.groups.libraries',
      items: [
        { to: '/browse', key: 'nav.allContent', query: { library: null }, icon: 'library' },
        ...libraries.map((library) => ({
          to: `/browse?library=${String(library.id)}`,
          key: `library-${String(library.id)}`,
          label: library.name,
          query: { library: String(library.id) },
          icon: libraryKindIcon(library.kind),
        })),
      ],
    },
  ];
}

const TO_LIBRARY: NavItem = {
  to: '/library/',
  key: 'nav.webLibrary',
  icon: 'book',
  external: true,
};

const TO_ADMIN: NavItem = { to: '/admin/', key: 'nav.admin', icon: 'shield', external: true };

interface NavOptions {
  area: Area;
  admin: boolean;
  webLibrary: boolean;
  libraries?: readonly NavLibrary[];
}

export function navGroups({
  area,
  admin,
  webLibrary,
  libraries = [],
}: NavOptions): readonly NavGroup[] {
  if (area === 'library') {
    const reading = [LIBRARY_GROUP, ...librariesGroup(libraries)];
    return admin ? [...reading, { key: 'nav.groups.manage', items: [TO_ADMIN] }] : reading;
  }
  if (!webLibrary) {
    return ADMIN_GROUPS;
  }
  return ADMIN_GROUPS.map((group, index) =>
    index === 0 ? { ...group, items: [...group.items, TO_LIBRARY] } : group,
  );
}

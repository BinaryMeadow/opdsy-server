import type { LibraryKind } from '../api/types';

export interface WebNamed {
  id: number;
  name: string;
}

interface WebProgress {
  progression: number;
  finished: boolean;
  modified: string;
}

export interface WebRating {
  value: number;
  count: number | null;
  source: string | null;
}

export interface WebCard {
  id: number;
  title: string;
  authors: WebNamed[];
  series: WebNamed | null;
  seriesPosition: number | null;
  formats: string[];
  kind: string;
  added: string;
  published: string | null;
  language: string | null;
  cover: string | null;
  progress: WebProgress | null;
  unavailable: boolean;
  favourite?: boolean;
  rating?: WebRating | null;
}

export interface WebPage<T> {
  total: number;
  skip: number;
  take: number;
  items: T[];
}

export interface WebShelf {
  key: string;
  title: string;
  libraryId: number | null;
  total: number;
  items: WebCard[];
  collectionId?: number | null;
}

export interface WebFavouriteFolder {
  libraryId: number;
  path: string;
  name: string;
  count: number;
  cover: string | null;
  read?: boolean;
}

interface WebReason {
  kind: 'rating' | 'series' | 'author';
  name: string | null;
}

export interface WebRecommendation {
  card: WebCard;
  reasons: WebReason[];
}

export interface WebHome {
  shelves: WebShelf[];
  folders: WebFavouriteFolder[];
}

export interface WebLibrarySummary {
  id: number;
  name: string;
  kind?: LibraryKind;
  organisation?: 'Filesystem' | 'Managed' | 'Hybrid';
  count: number;
}

export interface WebFolder {
  name: string;
  path: string;
  count: number;
  cover: string | null;
  favourite?: boolean;
  read?: boolean;
}

export interface WebFolders {
  libraryId: number;
  path: string;
  folders: WebFolder[];
  favourite?: boolean | null;
}

export interface WebFacetValue {
  value: string;
  label: string;
  count: number;
}

export interface WebFacets {
  libraries: WebFacetValue[];
  formats: WebFacetValue[];
  authors: WebFacetValue[];
  series: WebFacetValue[];
  tags: WebFacetValue[];
  languages: WebFacetValue[];
}

interface WebFile {
  id: number;
  mediaType: string;
  fileName: string;
  length: number;
  libraryId: number;
  libraryName: string;
  duration: number | null;
  trackTitle: string | null;
  relativePath: string;
}

export interface WebReaders {
  epub: boolean;
  pages: boolean;
  pdf: boolean;
  audio: boolean;
}

export interface WebPublicationDetail {
  card: WebCard;
  subtitle: string | null;
  description: string | null;
  publisher: string | null;
  numberOfPages: number | null;
  estimatedPages: number | null;
  duration: number | null;
  readingProgression: string | null;
  contributors: (WebNamed & { role: string })[];
  tags: WebNamed[];
  files: WebFile[];
  collections: WebNamed[];
  seriesItems: WebCard[];
  readers: WebReaders;
  preview: string | null;
  favourite: boolean;
  identifier: string;
  audiobookPackage: boolean;
}

export interface WebListing {
  id: number;
  name: string;
  total: number;
  items: WebCard[];
}

export interface WebAuthor extends WebListing {
  sortAs: string | null;
  biography: string | null;
  photo: string | null;
}

export interface WebCollectionSummary {
  id: number;
  name: string;
  description: string | null;
  count: number;
  coverPublicationId: number | null;
  cover: string | null;
  updatedAt: string;
  showOnHome: boolean;
  homeOrder: number | null;
  covers: string[] | null;
}

export type WebCollectionOrder = 'position' | 'added' | 'title';

export interface WebCollectionDetail extends WebListing {
  description: string | null;
  updatedAt: string;
  showOnHome: boolean;
  order: WebCollectionOrder;
}

export interface WebCollectionMembership {
  id: number;
  name: string;
  count: number;
  contains: boolean;
}

export interface WebPages {
  fileId: number;
  mediaType: string;
  readingProgression: string | null;
  pages: { index: number; mediaType: string; width: number | null; height: number | null }[];
}

interface WebTrack {
  index: number;
  fileId: number;
  mediaType: string;
  title: string | null;
  duration: number;
  start: number;
}

export interface WebAudiobook {
  duration: number;
  tracks: WebTrack[];
  chapters: { title: string; start: number }[];
}

export interface WebEpub {
  fileId: number;
  title: string | null;
  direction: string | null;
  spine: { index: number; href: string; mediaType: string; linear: boolean; size: number }[];
  toc: { label: string; href: string; depth: number }[];
}

export interface BookRating {
  value: number;
  count?: number | null;
  source?: string | null;
}

export interface MetadataOverride {
  title?: string | null;
  sortTitle?: string | null;
  subtitle?: string | null;
  authors?: string[] | null;
  language?: string | null;
  publisher?: string | null;
  description?: string | null;
  published?: string | null;
  series?: string | null;
  seriesPosition?: number | null;
  tags?: string[] | null;
  rating?: BookRating | null;
}

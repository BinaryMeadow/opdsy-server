import { describe, expect, it } from 'vitest';
import english from './locales/en-GB.json';
import { COMPLETE_LANGUAGES } from './languages';

interface Catalogue {
  [key: string]: string | Catalogue;
}

const sources = import.meta.glob<string>(['../**/*.{ts,tsx}', '!../**/*.test.{ts,tsx}'], {
  query: '?raw',
  import: 'default',
  eager: true,
});

const locales = import.meta.glob<Catalogue>('./locales/*.json', { import: 'default', eager: true });

function flatten(catalogue: Catalogue, prefix = ''): Map<string, string> {
  const result = new Map<string, string>();
  for (const [key, value] of Object.entries(catalogue)) {
    const path = prefix === '' ? key : `${prefix}.${key}`;
    if (typeof value === 'string') {
      result.set(path, value);
    } else {
      for (const [inner, text] of flatten(value, path)) {
        result.set(inner, text);
      }
    }
  }
  return result;
}

const source = flatten(english);

function has(key: string): boolean {
  return source.has(key) || (source.has(`${key}_one`) && source.has(`${key}_other`));
}

function variables(text: string): string[] {
  return [...text.matchAll(/\{\{(\w+)\}\}/g)].map((match) => match[1] ?? '').sort();
}

const dynamicKeys = [
  ...['system', 'dark', 'light'].map((item) => `appearance.themes.${item}`),
  ...['violet', 'sky', 'mint', 'sun', 'tangerine', 'rose', 'orchid', 'seafoam'].map(
    (item) => `appearance.accents.${item}`,
  ),
  ...['missing', 'unindexed', 'stale'].flatMap((state) => [
    `files.states.${state}`,
    `files.descriptions.${state}`,
    `files.empty.${state}`,
  ]),
  'health.statuses.healthy',
  'health.statuses.degraded',
  ...['edit', 'clear', 'rollback'].map((kind) => `history.kinds.${kind}`),
  ...['Information', 'Warning', 'Error', 'Debug'].map((level) => `logs.levels.${level}`),
  ...[
    'title',
    'subtitle',
    'sortTitle',
    'authors',
    'series',
    'seriesPosition',
    'language',
    'publisher',
    'published',
    'tags',
    'description',
  ].map((field) => `metadata.fields.${field}`),
  'metadata.invalid.seriesPosition',
  'metadata.invalid.published',
  'opds.v1',
  'opds.v2',
  ...['Filesystem', 'Managed', 'Hybrid'].flatMap((mode) => [
    `organisation.modes.${mode}.title`,
    `organisation.modes.${mode}.description`,
  ]),
  ...['directory', 'field', 'value', 'groupBy'].map((key) => `organisation.rule.${key}`),
  ...['account', 'library', 'organisation', 'scan'].flatMap((step) => [
    `setup.${step}.title`,
    `setup.${step}.short`,
    `setup.${step}.description`,
  ]),
  ...['running', 'completed', 'cancelled'].map((state) => `suggestions.scan.states.${state}`),
  ...['high', 'medium', 'low'].map((level) => `suggestions.confidence.${level}`),
  ...['authors', 'description', 'tags'].map((field) => `suggestions.editHint.${field}`),
  ...['server', 'file'].flatMap((target) => [
    `suggestions.targets.${target}`,
    `suggestions.targetHelp.${target}`,
    `suggestions.apply.${target}`,
    `suggestions.applying.${target}`,
    `suggestions.applyingStatus.${target}`,
    `suggestions.applySelected.${target}`,
    `suggestions.bulkMessage.${target}`,
  ]),
  ...['missing', 'unreadable', 'empty'].map((reason) => `library.offlineReasons.${reason}`),
  'users.roles.admin',
  'users.roles.reader',
];

describe('translation catalogues', () => {
  it('defines every key used in the source', () => {
    const used = new Set<string>(dynamicKeys);
    for (const text of Object.values(sources)) {
      for (const match of text.matchAll(/\bt\(\s*'([^']+)'/g)) {
        used.add(match[1] ?? '');
      }
      for (const match of text.matchAll(/key: '([a-z]+\.[A-Za-z.]+)'/g)) {
        used.add(match[1] ?? '');
      }
    }
    const missing = [...used].filter((key) => !has(key));
    expect(missing).toEqual([]);
    expect(used.size).toBeGreaterThan(300);
  });

  it('keeps catalogues free of dashes and aligned with English', () => {
    for (const [path, catalogue] of Object.entries(locales)) {
      for (const [key, text] of flatten(catalogue)) {
        expect(text, `${path} ${key}`).not.toMatch(/[\u2013\u2014]/);
        const english =
          source.get(key) ?? source.get(key.replace(/_(zero|one|two|few|many|other)$/, '_other'));
        expect(english, `${path} ${key} has no English source`).toBeDefined();
        if (english !== undefined && !/_(zero|one|two|few|many|other)$/.test(key)) {
          expect(variables(text), `${path} ${key}`).toEqual(variables(english));
        }
      }
    }
  });

  it('only treats well covered catalogues as complete', () => {
    for (const code of COMPLETE_LANGUAGES) {
      const catalogue = locales[`./locales/${code}.json`];
      expect(catalogue, code).toBeDefined();
      const keys = flatten(catalogue ?? {});
      const covered = [...source.keys()].filter((key) => keys.has(key)).length;
      expect(covered / source.size, code).toBeGreaterThanOrEqual(0.95);
    }
  });
});

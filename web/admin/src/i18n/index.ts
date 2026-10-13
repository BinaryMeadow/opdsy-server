import i18n from 'i18next';
import { initReactI18next } from 'react-i18next';
import source from './locales/en-GB.json';
import { SOURCE_LANGUAGE, findLanguage, isRtlLanguage, resolveLanguage } from './languages';

type Catalogue = Record<string, unknown>;

const catalogues = import.meta.glob<Catalogue>(['./locales/*.json', '!./locales/en-GB.json'], {
  import: 'default',
});

const loaded = new Set<string>([SOURCE_LANGUAGE]);

async function loadCatalogue(code: string): Promise<void> {
  if (loaded.has(code)) {
    return;
  }
  const loader = catalogues[`./locales/${code}.json`];
  if (loader === undefined) {
    return;
  }
  i18n.addResourceBundle(code, 'translation', await loader(), true, true);
  loaded.add(code);
}

export function effectiveLanguage(chosen: string | null): string {
  if (chosen !== null && findLanguage(chosen) !== undefined) {
    return findLanguage(chosen)?.code ?? SOURCE_LANGUAGE;
  }
  return resolveLanguage(navigator.languages) ?? SOURCE_LANGUAGE;
}

export function applyDocumentLanguage(code: string): void {
  document.documentElement.lang = code;
  document.documentElement.dir = isRtlLanguage(code) ? 'rtl' : 'ltr';
}

export async function changeLanguage(code: string): Promise<void> {
  await loadCatalogue(code);
  await i18n.changeLanguage(code);
  applyDocumentLanguage(code);
}

export async function initialiseI18n(chosen: string | null): Promise<void> {
  const code = effectiveLanguage(chosen);
  await i18n.use(initReactI18next).init({
    resources: { [SOURCE_LANGUAGE]: { translation: source } },
    lng: SOURCE_LANGUAGE,
    fallbackLng: SOURCE_LANGUAGE,
    interpolation: { escapeValue: false },
    returnNull: false,
  });
  await changeLanguage(code);
}

export { i18n };

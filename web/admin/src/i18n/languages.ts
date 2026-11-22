export interface Language {
  code: string;
  englishName: string;
  nativeName: string;
  rtl?: boolean;
}

const LANGUAGES: readonly Language[] = [
  { code: 'af', englishName: 'Afrikaans', nativeName: 'Afrikaans' },
  { code: 'am', englishName: 'Amharic', nativeName: 'አማርኛ' },
  { code: 'ar', englishName: 'Arabic', nativeName: 'العربية', rtl: true },
  { code: 'bg', englishName: 'Bulgarian', nativeName: 'Български' },
  { code: 'ca', englishName: 'Catalan', nativeName: 'Català' },
  { code: 'zh-CN', englishName: 'Chinese (PRC)', nativeName: '中文（简体）' },
  { code: 'zh-HK', englishName: 'Chinese (Hong Kong)', nativeName: '中文（香港）' },
  { code: 'zh-TW', englishName: 'Chinese (Taiwan)', nativeName: '中文（繁體）' },
  { code: 'hr', englishName: 'Croatian', nativeName: 'Hrvatski' },
  { code: 'cs', englishName: 'Czech', nativeName: 'Čeština' },
  { code: 'da', englishName: 'Danish', nativeName: 'Dansk' },
  { code: 'nl', englishName: 'Dutch', nativeName: 'Nederlands' },
  { code: 'en-GB', englishName: 'English (UK)', nativeName: 'English (UK)' },
  { code: 'en-US', englishName: 'English (US)', nativeName: 'English (US)' },
  { code: 'et', englishName: 'Estonian', nativeName: 'Eesti' },
  { code: 'fil', englishName: 'Filipino', nativeName: 'Filipino' },
  { code: 'fi', englishName: 'Finnish', nativeName: 'Suomi' },
  { code: 'fr-CA', englishName: 'French (Canada)', nativeName: 'Français (Canada)' },
  { code: 'fr-FR', englishName: 'French (France)', nativeName: 'Français (France)' },
  { code: 'de', englishName: 'German', nativeName: 'Deutsch' },
  { code: 'el', englishName: 'Greek', nativeName: 'Ελληνικά' },
  { code: 'hi', englishName: 'Hindi', nativeName: 'हिन्दी' },
  { code: 'hu', englishName: 'Hungarian', nativeName: 'Magyar' },
  { code: 'is', englishName: 'Icelandic', nativeName: 'Íslenska' },
  { code: 'id', englishName: 'Indonesian', nativeName: 'Indonesia' },
  { code: 'it', englishName: 'Italian', nativeName: 'Italiano' },
  { code: 'ja', englishName: 'Japanese', nativeName: '日本語' },
  { code: 'kk', englishName: 'Kazakh', nativeName: 'Қазақша' },
  { code: 'ko', englishName: 'Korean', nativeName: '한국어' },
  { code: 'lv', englishName: 'Latvian', nativeName: 'Latviešu' },
  { code: 'lt', englishName: 'Lithuanian', nativeName: 'Lietuvių' },
  { code: 'ms', englishName: 'Malay', nativeName: 'Melayu' },
  { code: 'no', englishName: 'Norwegian', nativeName: 'Norsk' },
  { code: 'pl', englishName: 'Polish', nativeName: 'Polski' },
  { code: 'pt-BR', englishName: 'Portuguese (Brazil)', nativeName: 'Português (Brasil)' },
  { code: 'pt-PT', englishName: 'Portuguese (Portugal)', nativeName: 'Português (Portugal)' },
  { code: 'ro', englishName: 'Romanian', nativeName: 'Română' },
  { code: 'ru', englishName: 'Russian', nativeName: 'Русский' },
  { code: 'sr', englishName: 'Serbian', nativeName: 'Српски' },
  { code: 'sk', englishName: 'Slovak', nativeName: 'Slovenčina' },
  { code: 'sl', englishName: 'Slovenian', nativeName: 'Slovenščina' },
  { code: 'es-419', englishName: 'Spanish (Latin America)', nativeName: 'Español (Latinoamérica)' },
  { code: 'es-ES', englishName: 'Spanish (Spain)', nativeName: 'Español (España)' },
  { code: 'sw', englishName: 'Swahili', nativeName: 'Kiswahili' },
  { code: 'sv', englishName: 'Swedish', nativeName: 'Svenska' },
  { code: 'th', englishName: 'Thai', nativeName: 'ไทย' },
  { code: 'tr', englishName: 'Turkish', nativeName: 'Türkçe' },
  { code: 'uk', englishName: 'Ukrainian', nativeName: 'Українська' },
  { code: 'ur', englishName: 'Urdu', nativeName: 'اردو', rtl: true },
  { code: 'vi', englishName: 'Vietnamese', nativeName: 'Tiếng Việt' },
  { code: 'zu', englishName: 'Zulu', nativeName: 'isiZulu' },
];

export const SOURCE_LANGUAGE = 'en-GB';

export const COMPLETE_LANGUAGES: ReadonlySet<string> = new Set([SOURCE_LANGUAGE]);

export const SELECTABLE_LANGUAGES: readonly Language[] = LANGUAGES.filter((language) =>
  COMPLETE_LANGUAGES.has(language.code),
);

const BY_CODE = new Map(LANGUAGES.map((language) => [language.code.toLowerCase(), language]));

const REGION_PREFERENCES: Readonly<Record<string, string>> = {
  'zh-hant': 'zh-TW',
  'zh-hans': 'zh-CN',
  'zh-mo': 'zh-TW',
  'zh-sg': 'zh-CN',
  zh: 'zh-CN',
  es: 'es-419',
  pt: 'pt-PT',
  en: 'en-GB',
  fr: 'fr-FR',
  nb: 'no',
  nn: 'no',
  in: 'id',
  tl: 'fil',
};

function findLanguage(code: string): Language | undefined {
  return BY_CODE.get(code.toLowerCase());
}

export function isRtlLanguage(code: string): boolean {
  return findLanguage(code)?.rtl === true;
}

function resolveOne(raw: string): string | null {
  const lower = raw.replace(/_/g, '-').toLowerCase();
  const exact = BY_CODE.get(lower);
  if (exact) {
    return exact.code;
  }
  const parts = lower.split('-');
  const base = parts[0] ?? lower;
  const special =
    REGION_PREFERENCES[lower] ??
    (parts.length > 2 ? REGION_PREFERENCES[`${base}-${parts[1] ?? ''}`] : undefined) ??
    REGION_PREFERENCES[base];
  if (special) {
    return special;
  }
  const sameBase = LANGUAGES.find((language) => language.code.toLowerCase().split('-')[0] === base);
  return sameBase?.code ?? null;
}

export function resolveLanguage(locales: readonly string[]): string | null {
  for (const raw of locales) {
    const resolved = raw ? resolveOne(raw) : null;
    if (resolved !== null && COMPLETE_LANGUAGES.has(resolved)) {
      return resolved;
    }
  }
  return null;
}

export function chooseLanguage(chosen: string | null, locales: readonly string[]): string {
  const picked = chosen === null ? undefined : findLanguage(chosen)?.code;
  if (picked !== undefined && COMPLETE_LANGUAGES.has(picked)) {
    return picked;
  }
  return resolveLanguage(locales) ?? SOURCE_LANGUAGE;
}

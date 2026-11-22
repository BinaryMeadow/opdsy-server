import { describe, expect, it } from 'vitest';
import { chooseLanguage, resolveLanguage, SELECTABLE_LANGUAGES } from './languages';

describe('language selection', () => {
  it('ignores browser languages whose catalogues are incomplete', () => {
    expect(chooseLanguage(null, ['ar'])).toBe('en-GB');
    expect(chooseLanguage(null, ['de-DE', 'ja'])).toBe('en-GB');
    expect(chooseLanguage(null, ['en-US'])).toBe('en-GB');
  });

  it('falls through to a later complete browser language', () => {
    expect(resolveLanguage(['de-DE', 'en'])).toBe('en-GB');
    expect(resolveLanguage(['ar', 'ja'])).toBeNull();
  });

  it('ignores a stored choice of an incomplete language', () => {
    expect(chooseLanguage('ar', ['ar'])).toBe('en-GB');
  });

  it('honours a stored choice of a complete language', () => {
    expect(chooseLanguage('en-gb', ['de'])).toBe('en-GB');
  });

  it('only offers complete languages in the picker', () => {
    expect(SELECTABLE_LANGUAGES.map((language) => language.code)).toEqual(['en-GB']);
  });
});

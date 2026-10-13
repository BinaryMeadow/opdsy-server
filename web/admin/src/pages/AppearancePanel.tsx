import type { ReactNode } from 'react';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { LANGUAGES } from '../i18n/languages';
import type { ThemePreference } from '../store/preferences';
import { usePreferences } from '../store/preferences';
import styles from '../styles/ui.module.css';
import { ACCENT_PRESETS } from '../theme/accents';
import { Field } from '../components/Field';
import appearanceStyles from './AppearancePanel.module.css';

const THEMES: readonly ThemePreference[] = ['system', 'dark', 'light'];

function ThemeChoice(): ReactNode {
  const { t } = useTranslation();
  const name = useId();
  const theme = usePreferences((state) => state.theme);
  const setTheme = usePreferences((state) => state.setTheme);
  return (
    <fieldset className={appearanceStyles.fieldset}>
      <legend className={styles.label}>{t('appearance.theme')}</legend>
      <div className={styles.row}>
        {THEMES.map((item) => (
          <label key={item} className={appearanceStyles.option}>
            <input
              type="radio"
              name={name}
              value={item}
              checked={theme === item}
              onChange={() => {
                setTheme(item);
              }}
            />
            {t(`appearance.themes.${item}`)}
          </label>
        ))}
      </div>
    </fieldset>
  );
}

function AccentChoice(): ReactNode {
  const { t } = useTranslation();
  const name = useId();
  const accent = usePreferences((state) => state.accent);
  const setAccent = usePreferences((state) => state.setAccent);
  return (
    <fieldset className={appearanceStyles.fieldset} aria-describedby={`${name}-hint`}>
      <legend className={styles.label}>{t('appearance.accent')}</legend>
      <div className={appearanceStyles.swatches}>
        {ACCENT_PRESETS.map((preset) => (
          <label key={preset.id} className={appearanceStyles.swatchOption}>
            <input
              type="radio"
              name={name}
              value={preset.id}
              checked={accent === preset.id}
              onChange={() => {
                setAccent(preset.id);
              }}
            />
            <span className={appearanceStyles.swatch} data-swatch={preset.id} aria-hidden="true" />
            {t(`appearance.accents.${preset.id}`)}
          </label>
        ))}
      </div>
      <p id={`${name}-hint`} className={styles.hint}>
        {t('appearance.accentHint')}
      </p>
    </fieldset>
  );
}

function LanguageChoice(): ReactNode {
  const { t, i18n } = useTranslation();
  const setLocale = usePreferences((state) => state.setLocale);
  return (
    <Field label={t('appearance.language')} hint={t('appearance.languageHint')}>
      {({ id, describedBy }) => (
        <select
          id={id}
          className={styles.input}
          aria-describedby={describedBy}
          value={i18n.language}
          onChange={(event) => {
            setLocale(event.target.value);
          }}
        >
          {LANGUAGES.map((language) => (
            <option key={language.code} value={language.code} lang={language.code}>
              {language.nativeName}
            </option>
          ))}
        </select>
      )}
    </Field>
  );
}

export function AppearancePanel(): ReactNode {
  return (
    <div className={styles.stack}>
      <ThemeChoice />
      <AccentChoice />
      <div className={appearanceStyles.language}>
        <LanguageChoice />
      </div>
    </div>
  );
}

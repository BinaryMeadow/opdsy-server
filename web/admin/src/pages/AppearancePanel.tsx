import type { ReactNode } from 'react';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { SELECTABLE_LANGUAGES } from '../i18n/languages';
import { BACKDROP_AREAS, PAGE_SIZES, usePageSize, usePreferences } from '../store/preferences';
import styles from '../styles/ui.module.css';
import { ACCENT_PRESETS } from '../theme/accents';
import { Checkbox, Field } from '../components/Field';
import appearanceStyles from './AppearancePanel.module.css';

function AccentChoice(): ReactNode {
  const { t } = useTranslation();
  const name = useId();
  const accent = usePreferences((state) => state.accent);
  const setAccent = usePreferences((state) => state.setAccent);
  return (
    <fieldset className={appearanceStyles.fieldset}>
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
          {SELECTABLE_LANGUAGES.map((language) => (
            <option key={language.code} value={language.code} lang={language.code}>
              {language.nativeName}
            </option>
          ))}
        </select>
      )}
    </Field>
  );
}

function BackdropChoice(): ReactNode {
  const { t } = useTranslation();
  const hintId = useId();
  const backdrops = usePreferences((state) => state.backdrops);
  const setBackdrop = usePreferences((state) => state.setBackdrop);
  return (
    <fieldset className={appearanceStyles.fieldset} aria-describedby={hintId}>
      <legend className={styles.label}>{t('appearance.parallax')}</legend>
      <span id={hintId} className={styles.hint}>
        {t('appearance.parallaxHint')}
      </span>
      {BACKDROP_AREAS.map((area) => (
        <Checkbox
          key={area}
          label={t(`appearance.backdrops.${area}`)}
          checked={backdrops[area]}
          onChange={(enabled) => {
            setBackdrop(area, enabled);
          }}
        />
      ))}
    </fieldset>
  );
}

function RecommendationsChoice(): ReactNode {
  const { t } = useTranslation();
  const enabled = usePreferences((state) => state.recommendations);
  const setEnabled = usePreferences((state) => state.setRecommendations);
  return (
    <Checkbox
      label={t('appearance.recommendations')}
      hint={t('appearance.recommendationsHint')}
      checked={enabled}
      onChange={setEnabled}
    />
  );
}

function PageSizeChoice(): ReactNode {
  const { t } = useTranslation();
  const pageSize = usePageSize();
  const setPageSize = usePreferences((state) => state.setPageSize);
  return (
    <Field label={t('appearance.pageSize')} hint={t('appearance.pageSizeHint')}>
      {({ id, describedBy }) => (
        <select
          id={id}
          className={styles.input}
          aria-describedby={describedBy}
          value={pageSize}
          onChange={(event) => {
            setPageSize(Number(event.target.value));
          }}
        >
          {PAGE_SIZES.map((size) => (
            <option key={size} value={size}>
              {t('library.pageSize.option', { count: size })}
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
      <AccentChoice />
      <div className={appearanceStyles.language}>
        <LanguageChoice />
      </div>
      <BackdropChoice />
      <RecommendationsChoice />
      <div className={appearanceStyles.language}>
        <PageSizeChoice />
      </div>
    </div>
  );
}

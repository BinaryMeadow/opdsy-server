import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useLibraries } from '../api/libraries';
import type { MetadataSettings, SuggestionScan } from '../api/metadata';
import {
  useCancelSuggestionScan,
  useStartSuggestionScan,
  useSuggestionScan,
  useUpdateMetadataSettings,
} from '../api/metadata';
import styles from '../styles/ui.module.css';
import { ErrorMessage } from './Feedback';
import { Checkbox, Field } from './Field';
import { Icon } from './Icon';
import { LibraryPicker } from './LibraryPicker';
import { ProviderApiKey } from './ProviderApiKey';
import { ProviderPriority } from './ProviderPriority';
import { Card } from './Page';
import { percent } from './SuggestionCard';

const MATCH_THRESHOLDS = [0.7, 0.8, 0.85, 0.9, 0.95] as const;

function AutoMatchSettings({ settings }: { settings: MetadataSettings }): ReactNode {
  const { t } = useTranslation();
  const update = useUpdateMetadataSettings();
  const thresholds = MATCH_THRESHOLDS.some((value) => value === settings.autoFillThreshold)
    ? MATCH_THRESHOLDS
    : [...MATCH_THRESHOLDS, settings.autoFillThreshold].sort((a, b) => a - b);
  return (
    <>
      <Checkbox
        label={t('suggestions.settings.autoMatch')}
        hint={t('suggestions.settings.autoMatchHint')}
        checked={settings.autoFillEnabled}
        disabled={update.isPending}
        onChange={(autoFillEnabled) => {
          update.mutate({ autoFillEnabled });
        }}
      />
      {settings.autoFillEnabled ? (
        <Field
          label={t('suggestions.settings.autoMatchThreshold')}
          hint={t('suggestions.settings.autoMatchThresholdHint')}
        >
          {({ id }) => (
            <select
              id={id}
              className={styles.input}
              value={String(settings.autoFillThreshold)}
              disabled={update.isPending}
              onChange={(event) => {
                update.mutate({ autoFillThreshold: Number(event.target.value) });
              }}
            >
              {thresholds.map((value) => (
                <option key={value} value={String(value)}>
                  {t('suggestions.atLeast', { value: percent(value) })}
                </option>
              ))}
            </select>
          )}
        </Field>
      ) : null}
    </>
  );
}

export function MetadataSettingsCard({ settings }: { settings: MetadataSettings }): ReactNode {
  const { t } = useTranslation();
  const update = useUpdateMetadataSettings();
  if (!settings.allowedByConfiguration) {
    return (
      <Card title={t('suggestions.settings.title')} icon="settings">
        <p className={styles.muted}>{t('suggestions.settings.blocked')}</p>
      </Card>
    );
  }
  return (
    <Card title={t('suggestions.settings.title')} icon="settings">
      <div className={styles.stack}>
        <p className={styles.muted}>{t('suggestions.settings.description')}</p>
        <Checkbox
          label={t('suggestions.settings.enabled')}
          info={t('info.metadataOnline')}
          checked={settings.enabled}
          disabled={update.isPending}
          onChange={(enabled) => {
            update.mutate({ enabled });
          }}
        />
        {settings.enabled ? (
          <Checkbox
            label={t('suggestions.settings.checkNew')}
            hint={t('suggestions.settings.checkNewHint')}
            checked={settings.checkNewEnabled}
            disabled={update.isPending}
            onChange={(checkNewEnabled) => {
              update.mutate({ checkNewEnabled });
            }}
          />
        ) : null}
        {settings.enabled ? (
          <Checkbox
            label={t('suggestions.settings.fastScan')}
            hint={t('suggestions.settings.fastScanHint')}
            checked={settings.fastScanEnabled}
            disabled={update.isPending}
            onChange={(fastScanEnabled) => {
              update.mutate({ fastScanEnabled });
            }}
          />
        ) : null}
        {settings.enabled ? <AutoMatchSettings settings={settings} /> : null}
        {settings.enabled ? (
          <fieldset className={styles.fieldset}>
            <legend className={styles.label}>{t('suggestions.settings.providers')}</legend>
            {settings.providers.map((provider) => (
              <div key={provider.id} className={styles.stack}>
                <Checkbox
                  label={provider.name}
                  checked={provider.enabled}
                  disabled={update.isPending || (provider.requiresApiKey && !provider.apiKeySet)}
                  hint={
                    provider.requiresApiKey && !provider.apiKeySet
                      ? t('suggestions.settings.needsKey')
                      : provider.attribution
                  }
                  onChange={(enabled) => {
                    update.mutate({ providers: { [provider.id]: { enabled } } });
                  }}
                />
                {provider.acceptsApiKey ? null : (
                  <a href={provider.termsUrl} rel="noreferrer">
                    {t('suggestions.settings.terms', { name: provider.name })}
                  </a>
                )}
                <ProviderApiKey provider={provider} online={settings.enabled} />
              </div>
            ))}
          </fieldset>
        ) : null}
        {settings.enabled ? <ProviderPriority settings={settings} /> : null}
        {update.isError ? <ErrorMessage error={update.error} /> : null}
      </div>
    </Card>
  );
}

export function SuggestionScanCard({ enabled }: { enabled: boolean }): ReactNode {
  const { t } = useTranslation();
  const libraries = useLibraries();
  const scan = useSuggestionScan();
  const start = useStartSuggestionScan();
  const cancel = useCancelSuggestionScan();
  const [libraryId, setLibraryId] = useState<number | null>(null);
  const state = scan.data;
  const running = state?.status === 'running';
  return (
    <Card title={t('suggestions.scan.title')} icon="radar">
      <div className={styles.stack}>
        <p className={styles.muted}>{t('suggestions.scan.description')}</p>
        <LibraryPicker
          libraries={libraries.data ?? []}
          value={libraryId}
          onChange={setLibraryId}
          allowAll
        />
        <div className={styles.row}>
          <button
            type="button"
            className={styles.primary}
            disabled={!enabled || running || start.isPending}
            onClick={() => {
              start.mutate(libraryId);
            }}
          >
            <Icon name="sparkle" size={18} />
            {t('suggestions.scan.start')}
          </button>
          {running ? (
            <button
              type="button"
              className={styles.button}
              disabled={cancel.isPending}
              onClick={() => {
                cancel.mutate();
              }}
            >
              {t('suggestions.scan.cancel')}
            </button>
          ) : null}
        </div>
        {enabled ? null : <p className={styles.hint}>{t('suggestions.scan.disabled')}</p>}
        {state === undefined || state.status === 'idle' ? null : <ScanProgress state={state} />}
        {start.isError ? <ErrorMessage error={start.error} /> : null}
      </div>
    </Card>
  );
}

function ScanProgress({ state }: { state: SuggestionScan }): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={styles.stack}>
      <progress
        className={styles.progress}
        max={Math.max(state.total, 1)}
        value={state.processed}
        aria-label={t('suggestions.scan.progressLabel')}
      />
      <p className={styles.muted} role="status">
        {t(`suggestions.scan.states.${state.status}`, {
          processed: state.processed,
          total: state.total,
          found: state.found,
          count: state.found,
        })}
      </p>
      {state.matched > 0 ? (
        <p className={styles.muted}>{t('suggestions.scan.matched', { count: state.matched })}</p>
      ) : null}
      {state.rated > 0 ? (
        <p className={styles.muted}>{t('suggestions.scan.rated', { count: state.rated })}</p>
      ) : null}
    </div>
  );
}

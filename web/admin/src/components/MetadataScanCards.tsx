import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useLibraries } from '../api/libraries';
import type { MetadataSettings } from '../api/metadata';
import {
  useCancelSuggestionScan,
  useStartSuggestionScan,
  useSuggestionScan,
  useUpdateMetadataSettings,
} from '../api/metadata';
import styles from '../styles/ui.module.css';
import { ErrorMessage } from './Feedback';
import { Checkbox } from './Field';
import { Icon } from './Icon';
import { LibraryPicker } from './LibraryPicker';
import { ProviderApiKey } from './ProviderApiKey';
import { ProviderPriority } from './ProviderPriority';
import { Card } from './Page';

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
        {state === undefined || state.status === 'idle' ? null : (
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
            {state.rated > 0 ? (
              <p className={styles.muted}>{t('suggestions.scan.rated', { count: state.rated })}</p>
            ) : null}
          </div>
        )}
        {start.isError ? <ErrorMessage error={start.error} /> : null}
      </div>
    </Card>
  );
}

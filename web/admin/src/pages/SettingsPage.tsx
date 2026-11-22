import type { TFunction } from 'i18next';
import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useCheckForUpdate, useSaveSettings, useSettings, useUpdateStatus } from '../api/system';
import type { Settings } from '../api/system';
import type { UpdateStatus } from '../api/types';
import { Checkbox } from '../components/Field';
import { ErrorMessage, QueryState, Status } from '../components/Feedback';
import { formatDateTime } from '../components/format';
import { Card, Page } from '../components/Page';
import styles from '../styles/ui.module.css';
import { AppearancePanel } from './AppearancePanel';
import { ConnectReaderCard } from './ConnectReaderCard';
import { DictionarySettings } from './DictionarySettings';
import { VoiceSettings } from './VoiceSettings';
import { ScanSettings, WebLibrarySettings } from './SettingsSections';
import { Icon } from '../components/Icon';

function updateMessage(status: UpdateStatus | undefined, t: TFunction): string | null {
  if (status?.enabled !== true) {
    return null;
  }
  if (status.checkFailed) {
    return t('updates.failed');
  }
  if (status.updateAvailable) {
    return t('update.available', { version: status.latestVersion ?? '' });
  }
  return status.checkedAt === null
    ? null
    : t('updates.upToDate', { date: formatDateTime(status.checkedAt) });
}

function updateTone(status: UpdateStatus | undefined): 'neutral' | 'success' | 'danger' {
  if (status?.checkFailed === true) {
    return 'danger';
  }
  return status?.updateAvailable === true ? 'neutral' : 'success';
}

function UpdateSettings({ settings }: { settings: Settings }): ReactNode {
  const { t } = useTranslation();
  const save = useSaveSettings();
  const status = useUpdateStatus();
  const check = useCheckForUpdate();
  const [enabled, setEnabled] = useState(settings.updateChecks);
  return (
    <div className={styles.stack} data-testid="update-settings">
      {save.isError ? <ErrorMessage error={save.error} /> : null}
      {check.isError ? <ErrorMessage error={check.error} /> : null}
      <Checkbox
        label={t('updates.enable')}
        info={t('info.updates')}
        hint={
          settings.updateChecksConfigured ? t('updates.hint') : t('updates.disabledByConfiguration')
        }
        checked={enabled && settings.updateChecksConfigured}
        disabled={!settings.updateChecksConfigured || save.isPending}
        onChange={(updateChecks) => {
          setEnabled(updateChecks);
          save.mutate(
            { updateChecks },
            {
              onError: () => {
                setEnabled(!updateChecks);
              },
            },
          );
        }}
      />
      <div className={styles.row}>
        <button
          type="button"
          className={styles.button}
          disabled={!enabled || !settings.updateChecksConfigured || check.isPending}
          onClick={() => {
            check.mutate();
          }}
        >
          <Icon name="retry" size={18} />
          {t('updates.checkNow')}
        </button>
        <Status
          message={updateMessage(check.data ?? status.data, t)}
          tone={updateTone(check.data ?? status.data)}
        />
      </div>
    </div>
  );
}

function ServerSettings({ settings }: { settings: Settings }): ReactNode {
  const { t } = useTranslation();
  const yesNo = (value: boolean): string => (value ? t('common.yes') : t('common.no'));
  return (
    <dl className={styles.definitions} data-testid="server-settings">
      <dt>{t('settings.configDirectory')}</dt>
      <dd>
        <code>{settings.configDirectory}</code>
      </dd>
      <dt>{t('settings.booksDirectory')}</dt>
      <dd>
        <code>{settings.booksDirectory}</code>
      </dd>
      <dt>{t('settings.missingGrace')}</dt>
      <dd>
        <code>{settings.missingGracePeriod}</code>
      </dd>
      <dt>{t('settings.insecureHttp')}</dt>
      <dd>{yesNo(settings.allowInsecureLocalHttp)}</dd>
    </dl>
  );
}

export function SettingsPage(): ReactNode {
  const { t } = useTranslation();
  const settings = useSettings();
  return (
    <Page icon="settings" title={t('settings.title')} description={t('settings.description')}>
      <ConnectReaderCard />
      <Card title={t('appearance.title')} icon="palette">
        <AppearancePanel />
      </Card>
      <Card title={t('settings.webLibrary.title')} icon="library">
        <QueryState query={settings}>{(data) => <WebLibrarySettings settings={data} />}</QueryState>
      </Card>
      <Card title={t('dictionary.title')} icon="dictionary">
        <DictionarySettings />
      </Card>
      <Card title={t('voices.title')} icon="speaker">
        <VoiceSettings />
      </Card>
      <Card title={t('settings.scanning.title')} icon="radar">
        <QueryState query={settings}>{(data) => <ScanSettings settings={data} />}</QueryState>
      </Card>
      <Card title={t('updates.title')} icon="bell">
        <QueryState query={settings}>{(data) => <UpdateSettings settings={data} />}</QueryState>
      </Card>
      <Card title={t('settings.server')} icon="server">
        <p className={styles.muted}>{t('settings.serverDescription')}</p>
        <QueryState query={settings}>{(data) => <ServerSettings settings={data} />}</QueryState>
      </Card>
    </Page>
  );
}

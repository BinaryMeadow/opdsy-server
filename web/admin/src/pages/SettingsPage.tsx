import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useSettings } from '../api/system';
import type { Settings } from '../api/system';
import { QueryState } from '../components/Feedback';
import { Card, Page } from '../components/Page';
import styles from '../styles/ui.module.css';
import { AppearancePanel } from './AppearancePanel';
import { ConnectReaderCard } from './ConnectReaderCard';
import { DictionarySettings } from './DictionarySettings';
import { VoiceSettings } from './VoiceSettings';
import { ScanSettings, WebLibrarySettings } from './SettingsSections';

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
      <Card title={t('settings.server')} icon="server">
        <p className={styles.muted}>{t('settings.serverDescription')}</p>
        <QueryState query={settings}>{(data) => <ServerSettings settings={data} />}</QueryState>
      </Card>
    </Page>
  );
}

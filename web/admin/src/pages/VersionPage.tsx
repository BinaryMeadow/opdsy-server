import type { TFunction } from 'i18next';
import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  useCheckForUpdate,
  useSaveSettings,
  useSettings,
  useUpdateStatus,
  useVersionNotes,
} from '../api/system';
import type { ReleaseNotesEntry, Settings } from '../api/system';
import type { UpdateStatus } from '../api/types';
import { CopyButton } from '../components/CopyButton';
import { Checkbox } from '../components/Field';
import { ErrorMessage, QueryState, Status } from '../components/Feedback';
import { formatDate, formatDateTime } from '../components/format';
import { Icon } from '../components/Icon';
import { Card, Page } from '../components/Page';
import { ReleaseNoteText } from '../components/ReleaseNoteText';
import styles from '../styles/ui.module.css';
import { VersionBadge } from './DashboardVersion';
import version from './VersionPage.module.css';

const CHANGELOG_URL = 'https://github.com/BinaryMeadow/opdsy-server/blob/main/CHANGELOG.md';

function updateMessage(status: UpdateStatus | undefined, t: TFunction): string | null {
  if (status?.enabled !== true) {
    return null;
  }
  if (status.checkFailed) {
    return t('updates.failed');
  }
  return status.updateAvailable || status.checkedAt === null
    ? null
    : t('updates.upToDate', { date: formatDateTime(status.checkedAt) });
}

function updateTone(status: UpdateStatus | undefined): 'success' | 'danger' {
  return status?.checkFailed === true ? 'danger' : 'success';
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

function Overview({ status }: { status: UpdateStatus }): ReactNode {
  const { t } = useTranslation();
  return (
    <dl className={styles.definitions} data-testid="version-overview">
      <dt>{t('version.current')}</dt>
      <dd>
        <code>{status.currentVersion}</code>
      </dd>
      {status.latestVersion === null ? null : (
        <>
          <dt>{t('version.latest')}</dt>
          <dd>
            <code>{status.latestVersion}</code>
          </dd>
        </>
      )}
      <dt>{t('version.lastChecked')}</dt>
      <dd>{status.checkedAt === null ? t('version.never') : formatDateTime(status.checkedAt)}</dd>
      <dt>{t('version.status')}</dt>
      <dd>
        <VersionBadge status={status} />
      </dd>
    </dl>
  );
}

function Upgrade({ status }: { status: UpdateStatus }): ReactNode {
  const { t } = useTranslation();
  return (
    <section className={version.available} data-testid="version-upgrade" aria-live="polite">
      <h3 className={version.availableTitle}>
        <Icon name="download" size={18} />
        {t('update.available', { version: status.latestVersion ?? '' })}
      </h3>
      <p>{t('update.instructions')}</p>
      {status.upgradeCommand === null ? null : (
        <div className={styles.row}>
          <code className={styles.code}>{status.upgradeCommand}</code>
          <CopyButton value={status.upgradeCommand} label={t('update.copyCommand')} />
        </div>
      )}
      <a href={status.releaseUrl ?? CHANGELOG_URL} rel="noreferrer">
        {t('update.releaseNotes')}
      </a>
    </section>
  );
}

function Notes({ notes }: { notes: ReleaseNotesEntry | null }): ReactNode {
  const { t } = useTranslation();
  if (notes === null) {
    return <p className={styles.muted}>{t('version.noNotes')}</p>;
  }
  return (
    <div className={version.groups} data-testid="version-notes">
      {notes.date === null ? null : (
        <p className={styles.caption}>{t('version.released', { date: formatDate(notes.date) })}</p>
      )}
      {notes.groups.map((group) => (
        <section key={group.title}>
          <h3 className={version.groupTitle}>{group.title}</h3>
          <ul className={version.items}>
            {group.items.map((item) => (
              <li key={item}>
                <ReleaseNoteText text={item} />
              </li>
            ))}
          </ul>
        </section>
      ))}
    </div>
  );
}

export function VersionPage(): ReactNode {
  const { t } = useTranslation();
  const status = useUpdateStatus();
  const settings = useSettings();
  const notes = useVersionNotes();
  return (
    <Page icon="sync" title={t('version.title')} description={t('version.description')}>
      <Card title={t('version.server')} icon="server">
        <QueryState query={status}>{(data) => <Overview status={data} />}</QueryState>
      </Card>
      <Card title={t('updates.title')} icon="bell">
        <div className={styles.stack}>
          <QueryState query={settings}>{(data) => <UpdateSettings settings={data} />}</QueryState>
          {status.data?.updateAvailable === true ? <Upgrade status={status.data} /> : null}
        </div>
      </Card>
      <Card
        title={t('version.whatsNew', { version: notes.data?.currentVersion ?? '' })}
        icon="sparkle"
        actions={
          <a className={styles.ghost} href={CHANGELOG_URL} rel="noreferrer">
            {t('version.changelog')}
          </a>
        }
      >
        <QueryState query={notes}>{(data) => <Notes notes={data.notes} />}</QueryState>
      </Card>
    </Page>
  );
}

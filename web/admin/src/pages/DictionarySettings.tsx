import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { DictionaryPack } from '../api/dictionaries';
import { useDictionaries, useInstallDictionary, useRemoveDictionary } from '../api/dictionaries';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { ErrorMessage, QueryState, Status } from '../components/Feedback';
import { formatBytes, formatNumber } from '../components/format';
import { Icon } from '../components/Icon';
import { InfoTip } from '../components/InfoTip';
import styles from '../styles/ui.module.css';

function Attribution({ text }: { text: string }): ReactNode {
  const { t } = useTranslation();
  return (
    <details>
      <summary>{t('dictionary.attribution')}</summary>
      {text
        .split(/\n\s*\n/)
        .map((paragraph) => paragraph.replace(/\s*\n\s*/g, ' ').trim())
        .filter((paragraph) => paragraph !== '')
        .map((paragraph, index) => (
          <p key={String(index)} className={styles.muted}>
            {paragraph}
          </p>
        ))}
    </details>
  );
}

function PackRow({ pack }: { pack: DictionaryPack }): ReactNode {
  const { t } = useTranslation();
  const install = useInstallDictionary();
  const remove = useRemoveDictionary();
  const [confirming, setConfirming] = useState(false);
  const busy = install.isPending || remove.isPending;
  return (
    <div className={styles.stack} data-testid={`dictionary-${pack.id}`}>
      {install.isError ? <ErrorMessage error={install.error} /> : null}
      {remove.isError ? <ErrorMessage error={remove.error} /> : null}
      <dl className={styles.definitions}>
        <dt>{t('dictionary.pack')}</dt>
        <dd>{t('dictionary.packName', { name: pack.name, version: pack.version })}</dd>
        <dt>{t('dictionary.source')}</dt>
        <dd>{pack.source}</dd>
        <dt>{t('dictionary.licence')}</dt>
        <dd>{pack.licence}</dd>
        <dt>{t('dictionary.size')}</dt>
        <dd>{formatBytes(pack.bytes)}</dd>
        {pack.entryCount === null ? null : (
          <>
            <dt>{t('dictionary.entries')}</dt>
            <dd>{formatNumber(pack.entryCount)}</dd>
          </>
        )}
      </dl>
      {pack.attribution === null ? null : <Attribution text={pack.attribution} />}
      <div className={styles.row}>
        {pack.installed ? (
          <button
            type="button"
            className={styles.danger}
            disabled={busy}
            onClick={() => {
              setConfirming(true);
            }}
          >
            <Icon name="trash" size={18} />
            {t('dictionary.remove')}
          </button>
        ) : (
          <button
            type="button"
            className={styles.primary}
            disabled={busy}
            onClick={() => {
              install.mutate(pack.id);
            }}
          >
            <Icon name="download" size={18} />
            {install.isPending ? t('dictionary.downloading') : t('dictionary.download')}
          </button>
        )}
        <Status
          message={pack.installed ? t('dictionary.installed') : t('dictionary.notInstalled')}
          tone={pack.installed ? 'success' : 'neutral'}
        />
      </div>
      <ConfirmDialog
        open={confirming}
        title={t('dictionary.removeTitle')}
        message={t('dictionary.removeMessage', { name: pack.name })}
        confirmLabel={t('dictionary.remove')}
        destructive
        busy={remove.isPending}
        onCancel={() => {
          setConfirming(false);
        }}
        onConfirm={() => {
          remove.mutate(pack.id, {
            onSettled: () => {
              setConfirming(false);
            },
          });
        }}
      />
    </div>
  );
}

export function DictionarySettings(): ReactNode {
  const { t } = useTranslation();
  const packs = useDictionaries();
  return (
    <div className={styles.stack} data-testid="dictionary-settings">
      <p className={styles.muted}>
        {t('dictionary.description')}{' '}
        <InfoTip label={t('dictionary.title')}>{t('dictionary.info')}</InfoTip>
      </p>
      <QueryState query={packs}>
        {(data) => data.map((pack) => <PackRow key={pack.id} pack={pack} />)}
      </QueryState>
    </div>
  );
}

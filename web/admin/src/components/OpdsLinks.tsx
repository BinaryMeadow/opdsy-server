import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import styles from '../styles/ui.module.css';
import { CopyButton } from './CopyButton';
import linkStyles from './OpdsLinks.module.css';
import { QrCode } from './QrCode';

type Version = 'v2' | 'v1';

export interface CatalogueLinks {
  v2: string;
  v1: string;
}

export function catalogueLinks(origin: string = window.location.origin): CatalogueLinks {
  return { v2: `${origin}/opds/v2`, v1: `${origin}/opds/v1.2` };
}

export function OpdsUrls({ links }: { links: CatalogueLinks }): ReactNode {
  const { t } = useTranslation();
  return (
    <dl className={linkStyles.urls}>
      {(['v2', 'v1'] as const).map((version) => (
        <div key={version} className={linkStyles.url}>
          <dt className={styles.label}>{t(`opds.${version}`)}</dt>
          <dd className={linkStyles.value}>
            <code className={styles.code} data-testid={`opds-${version}`}>
              {links[version]}
            </code>
            <CopyButton
              value={links[version]}
              label={t('opds.copy', { version: t(`opds.${version}`) })}
            />
          </dd>
        </div>
      ))}
    </dl>
  );
}

export function OpdsQr({ links }: { links: CatalogueLinks }): ReactNode {
  const { t } = useTranslation();
  const [version, setVersion] = useState<Version>('v2');
  return (
    <div className={linkStyles.qrBlock}>
      <div className={styles.tabs} role="group" aria-label={t('opds.qrVersion')}>
        {(['v2', 'v1'] as const).map((item) => (
          <button
            key={item}
            type="button"
            className={styles.tab}
            aria-pressed={version === item}
            onClick={() => {
              setVersion(item);
            }}
          >
            {t(`opds.${item}`)}
          </button>
        ))}
      </div>
      <div className={linkStyles.qrFrame}>
        <QrCode value={links[version]} label={t('opds.qrLabel', { url: links[version] })} />
      </div>
      <p className={styles.hint}>{t('opds.qrHint')}</p>
    </div>
  );
}

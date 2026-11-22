import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { CopyButton } from '../components/CopyButton';
import { cx } from '../components/format';
import styles from '../styles/ui.module.css';
import guideStyles from './AppPasswordGuide.module.css';

const ADDRESSES = [
  { key: 'v2', path: '/opds/v2' },
  { key: 'v12', path: '/opds/v1.2' },
] as const;

function Detail({ term, value, hint }: { term: string; value: string; hint?: string }): ReactNode {
  const { t } = useTranslation();
  return (
    <>
      <dt>{term}</dt>
      <dd>
        <span className={guideStyles.value}>
          <code className={guideStyles.code}>{value}</code>
          <CopyButton value={value} label={t('appPasswords.guide.copy', { term })} />
        </span>
        {hint === undefined ? null : <span className={styles.guideText}>{hint}</span>}
      </dd>
    </>
  );
}

export function AppPasswordGuide({ userName }: { userName: string }): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={styles.stack}>
      <p>{t('appPasswords.description')}</p>
      <ol className={guideStyles.steps}>
        <li>{t('appPasswords.guide.stepCreate')}</li>
        <li>{t('appPasswords.guide.stepCopy')}</li>
        <li>
          {t('appPasswords.guide.stepApp')}
          <dl className={cx(styles.definitions, guideStyles.details)}>
            {ADDRESSES.map((address) => (
              <Detail
                key={address.key}
                term={t(`appPasswords.guide.${address.key}`)}
                value={window.location.origin + address.path}
                hint={t(`appPasswords.guide.${address.key}Hint`)}
              />
            ))}
            <Detail term={t('appPasswords.guide.userName')} value={userName} />
            <dt>{t('appPasswords.guide.password')}</dt>
            <dd>
              <span className={styles.guideText}>{t('appPasswords.guide.passwordText')}</span>
            </dd>
          </dl>
        </li>
        <li>{t('appPasswords.guide.stepRevoke')}</li>
      </ol>
    </div>
  );
}

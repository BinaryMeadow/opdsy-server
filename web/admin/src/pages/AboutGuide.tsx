import type { ReactNode } from 'react';
import { Fragment } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import type { IconName } from '../components/Icon';
import { InfoTip } from '../components/InfoTip';
import { Card } from '../components/Page';
import styles from '../styles/ui.module.css';

interface GuideItem {
  key: string;
  path?: string;
  info?: boolean;
}

interface Guide {
  key: string;
  icon: IconName;
  to: string;
  items: readonly GuideItem[];
}

const GUIDES: readonly Guide[] = [
  {
    key: 'apps',
    icon: 'link',
    to: '/libraries',
    items: [
      { key: 'v2', path: '/opds/v2', info: true },
      { key: 'v12', path: '/opds/v1.2' },
      { key: 'signIn', info: true },
    ],
  },
  {
    key: 'access',
    icon: 'users',
    to: '/users',
    items: [
      { key: 'readers' },
      { key: 'admins' },
      { key: 'libraries', info: true },
      { key: 'limited' },
      { key: 'https', info: true },
    ],
  },
  {
    key: 'scanning',
    icon: 'radar',
    to: '/scans',
    items: [{ key: 'watcher' }, { key: 'rescan' }, { key: 'manual' }, { key: 'attention' }],
  },
  {
    key: 'metadata',
    icon: 'sparkle',
    to: '/metadata',
    items: [{ key: 'off', info: true }, { key: 'suggestions' }, { key: 'fix' }, { key: 'history' }],
  },
  {
    key: 'data',
    icon: 'database',
    to: '/data',
    items: [{ key: 'config', info: true }, { key: 'books' }, { key: 'backups' }],
  },
];

function GuideCard({ guide }: { guide: Guide }): ReactNode {
  const { t } = useTranslation();
  const base = `about.guide.${guide.key}`;
  return (
    <Card title={t(`${base}.title`)} icon={guide.icon}>
      <div className={styles.stack}>
        <p>{t(`${base}.intro`)}</p>
        <dl className={styles.definitions}>
          {guide.items.map((item) => {
            const term = t(`${base}.items.${item.key}.term`);
            return (
              <Fragment key={item.key}>
                <dt>
                  {term}
                  {item.info === true ? (
                    <InfoTip label={term}>{t(`${base}.items.${item.key}.info`)}</InfoTip>
                  ) : null}
                </dt>
                <dd>
                  {item.path === undefined ? null : (
                    <code className={styles.guideCode}>{window.location.origin + item.path}</code>
                  )}
                  <span className={styles.guideText}>{t(`${base}.items.${item.key}.text`)}</span>
                </dd>
              </Fragment>
            );
          })}
        </dl>
        <p>
          <Link to={guide.to}>{t(`${base}.link`)}</Link>
        </p>
      </div>
    </Card>
  );
}

export function GuideCards(): ReactNode {
  return GUIDES.map((guide) => <GuideCard key={guide.key} guide={guide} />);
}

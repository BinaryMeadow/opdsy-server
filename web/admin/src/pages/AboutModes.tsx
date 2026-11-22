import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Card } from '../components/Page';
import { TableWrap } from '../components/TableWrap';
import styles from '../styles/ui.module.css';

const MODES = ['filesystem', 'managed', 'hybrid'] as const;
const MODE_COLUMNS = ['folders', 'moves', 'duplicates', 'bestFor'] as const;
const CHOICES = ['filesystem', 'managed', 'hybrid', 'change'] as const;
const RULES = ['group', 'flatten', 'tag'] as const;
const FALLBACK_BOOKS = ['series', 'author', 'none'] as const;

interface SimpleTableProps {
  caption: string;
  headers: readonly string[];
  rows: readonly (readonly ReactNode[])[];
  rowHeaders?: boolean;
}

function SimpleTable({ caption, headers, rows, rowHeaders = false }: SimpleTableProps): ReactNode {
  return (
    <TableWrap label={caption}>
      <table className={styles.table}>
        <caption className={styles.visuallyHidden}>{caption}</caption>
        <thead>
          <tr>
            {headers.map((header) => (
              <th key={header} scope="col">
                {header}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {rows.map((cells, row) => (
            <tr key={row}>
              {cells.map((cell, column) =>
                rowHeaders && column === 0 ? (
                  <th key={column} scope="row">
                    {cell}
                  </th>
                ) : (
                  <td key={column}>{cell}</td>
                ),
              )}
            </tr>
          ))}
        </tbody>
      </table>
    </TableWrap>
  );
}

export function ModesCard(): ReactNode {
  const { t } = useTranslation();
  return (
    <Card title={t('about.modes.title')} icon="organisation">
      <div className={styles.stack} data-testid="about-modes">
        <p>{t('about.modes.intro')}</p>
        <SimpleTable
          caption={t('about.modes.title')}
          rowHeaders
          headers={[t('about.modes.mode'), ...MODE_COLUMNS.map((c) => t(`about.modes.${c}`))]}
          rows={MODES.map((mode) => [
            t(`about.modes.${mode}.name`),
            ...MODE_COLUMNS.map((c) => t(`about.modes.${mode}.${c}`)),
          ])}
        />
        <p className={styles.hint}>{t('about.modes.same')}</p>
      </div>
    </Card>
  );
}

export function ChoosingCard(): ReactNode {
  const { t } = useTranslation();
  return (
    <Card title={t('about.choose.title')} icon="info">
      <ul className={styles.stack}>
        {CHOICES.map((choice) => (
          <li key={choice}>{t(`about.choose.${choice}`)}</li>
        ))}
      </ul>
    </Card>
  );
}

export function HybridCard(): ReactNode {
  const { t } = useTranslation();
  return (
    <Card title={t('about.hybrid.title')} icon="filter">
      <div className={styles.stack}>
        <p>{t('about.hybrid.intro')}</p>
        <SimpleTable
          caption={t('about.hybrid.title')}
          headers={[t('about.hybrid.rule'), t('about.hybrid.onDisk'), t('about.hybrid.shown')]}
          rows={RULES.map((rule) => [
            t(`about.hybrid.rules.${rule}.rule`),
            <code key="disk">{t(`about.hybrid.rules.${rule}.disk`)}</code>,
            <code key="shown">{t(`about.hybrid.rules.${rule}.shown`)}</code>,
          ])}
        />
        <p className={styles.hint}>{t('about.hybrid.order')}</p>
      </div>
    </Card>
  );
}

export function TemplatesCard(): ReactNode {
  const { t } = useTranslation();
  return (
    <Card title={t('about.templates.title')} icon="folder">
      <div className={styles.stack}>
        <p>{t('about.templates.intro')}</p>
        <p>{t('about.templates.fallbacks')}</p>
        <dl className={styles.definitions}>
          <dt>{t('about.templates.template')}</dt>
          <dd>
            <code>{t('about.templates.templateValue')}</code>
          </dd>
          <dt>{t('about.templates.fallbackList')}</dt>
          <dd>
            <code>{t('about.templates.fallbackOne')}</code>
            {t('about.templates.listSeparator')}
            <code>{t('about.templates.fallbackTwo')}</code>
          </dd>
        </dl>
        <SimpleTable
          caption={t('about.templates.example')}
          headers={[t('about.templates.book'), t('about.templates.filed')]}
          rows={FALLBACK_BOOKS.map((book) => [
            t(`about.templates.books.${book}.book`),
            <code key="filed">{t(`about.templates.books.${book}.filed`)}</code>,
          ])}
        />
        <p className={styles.hint}>{t('about.templates.where')}</p>
      </div>
    </Card>
  );
}

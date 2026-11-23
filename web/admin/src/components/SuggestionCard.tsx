import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import type { MetadataSuggestion, MetadataValues, SuggestionTarget } from '../api/metadata';
import styles from '../styles/ui.module.css';
import { CoverPreview } from './CoverPreview';
import { plainText } from './format';
import { Icon } from './Icon';
import { Card } from './Page';
import { SourceLink } from './SourceLink';
import { TableWrap } from './TableWrap';

const DESCRIPTION_PREVIEW = 220;

export function percent(score: number): string {
  return `${String(Math.round(score * 100))}%`;
}

function confidence(score: number): { level: 'high' | 'medium' | 'low'; className: string } {
  if (score >= 0.85) {
    return { level: 'high', className: styles.badgeSuccess ?? '' };
  }
  if (score >= 0.7) {
    return { level: 'medium', className: styles.badgeAccent ?? '' };
  }
  return { level: 'low', className: styles.badgeWarning ?? '' };
}

function trimmed(html: string | null): string {
  const value = plainText(html).join(' ');
  return value.length > DESCRIPTION_PREVIEW ? `${value.slice(0, DESCRIPTION_PREVIEW)}…` : value;
}

function display(field: string, values: MetadataValues): string {
  switch (field) {
    case 'authors':
      return values.authors.join(', ');
    case 'tags':
      return values.tags.join(', ');
    case 'series':
      return values.series === null
        ? ''
        : `${values.series}${values.seriesPosition === null ? '' : ` #${String(values.seriesPosition)}`}`;
    case 'description':
      return trimmed(values.description);
    case 'title':
    case 'subtitle':
    case 'publisher':
    case 'published':
    case 'language':
      return values[field] ?? '';
    default:
      return '';
  }
}

interface SuggestionCardProps {
  suggestion: MetadataSuggestion;
  target: SuggestionTarget;
  busy: boolean;
  applying: boolean;
  onApply: (suggestion: MetadataSuggestion) => void;
  onDismiss: (suggestion: MetadataSuggestion) => void;
}

function FieldRow({ field, suggestion }: { field: string; suggestion: MetadataSuggestion }) {
  const { t } = useTranslation();
  if (field === 'cover') {
    return (
      <tr>
        <th scope="row">{t('suggestions.cover')}</th>
        <td>
          <CoverPreview
            src={
              suggestion.hasCover
                ? `/api/admin/publications/${String(suggestion.publicationId)}/cover`
                : null
            }
            alt={t('suggestions.currentCover')}
            fallback={t('suggestions.noCover')}
          />
        </td>
        <td>
          <CoverPreview
            src={`/api/admin/metadata/suggestions/${String(suggestion.id)}/cover`}
            alt={t('suggestions.newCover')}
            fallback={t('suggestions.newCover')}
          />
        </td>
      </tr>
    );
  }
  const current = display(field, suggestion.current);
  return (
    <tr>
      <th scope="row">{t(`metadata.fields.${field}`)}</th>
      <td className={current === '' ? styles.muted : undefined}>
        {current === '' ? t('suggestions.empty') : current}
      </td>
      <td>{display(field, suggestion.proposed)}</td>
    </tr>
  );
}

export function SuggestionCard({
  suggestion,
  target,
  busy,
  applying,
  onApply,
  onDismiss,
}: SuggestionCardProps): ReactNode {
  const { t } = useTranslation();
  const badge = confidence(suggestion.score);
  const blocked = target === 'file' && !suggestion.canWriteFile;
  const title = suggestion.title === '' ? t('duplicates.publication') : suggestion.title;
  return (
    <Card
      title={title}
      icon="publications"
      headingLevel={3}
      actions={
        <span className={badge.className}>
          {t(`suggestions.confidence.${badge.level}`, { value: percent(suggestion.score) })}
        </span>
      }
    >
      <div className={styles.stack}>
        <p className={styles.muted}>
          {suggestion.authors.join(', ')}
          {suggestion.authors.length > 0 ? ' · ' : ''}
          {t('suggestions.from', { provider: suggestion.providerName })}
          {suggestion.sourceUrl === null ? null : (
            <>
              {' · '}
              <SourceLink url={suggestion.sourceUrl} provider={suggestion.providerName} />
            </>
          )}
          {' · '}
          <Link to={`/publications/${String(suggestion.publicationId)}`}>
            {t('suggestions.open')}
          </Link>
        </p>
        <TableWrap label={title}>
          <table className={styles.table}>
            <caption className={styles.visuallyHidden}>
              {t('suggestions.changes', { title })}
            </caption>
            <thead>
              <tr>
                <th scope="col">{t('suggestions.field')}</th>
                <th scope="col">{t('suggestions.current')}</th>
                <th scope="col">{t('suggestions.proposed')}</th>
              </tr>
            </thead>
            <tbody>
              {suggestion.fields.map((field) => (
                <FieldRow key={field} field={field} suggestion={suggestion} />
              ))}
            </tbody>
          </table>
        </TableWrap>
        <div className={styles.row}>
          <button
            type="button"
            className={styles.primary}
            disabled={busy || blocked}
            title={blocked ? t('suggestions.fileUnsupported') : undefined}
            aria-busy={applying}
            onClick={() => {
              onApply(suggestion);
            }}
          >
            {applying ? (
              <span className={styles.spinner} aria-hidden="true" />
            ) : (
              <Icon name="check" size={18} />
            )}
            {t(applying ? `suggestions.applying.${target}` : `suggestions.apply.${target}`)}
          </button>
          <button
            type="button"
            className={styles.button}
            disabled={busy}
            onClick={() => {
              onDismiss(suggestion);
            }}
          >
            {t('suggestions.dismiss')}
          </button>
        </div>
        {blocked ? <p className={styles.hint}>{t('suggestions.fileUnsupported')}</p> : null}
      </div>
    </Card>
  );
}

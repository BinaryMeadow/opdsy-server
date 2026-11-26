import { useId, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { MetadataSuggestion, MetadataValues } from '../api/metadata';
import styles from '../styles/ui.module.css';
import { CoverPreview } from './CoverPreview';
import { formatRating, plainText } from './format';
import type { Draft } from './suggestionEdits';

const DESCRIPTION_PREVIEW = 220;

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
    case 'rating':
      return values.rating ? formatRating(values.rating) : '';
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

interface RowProps {
  field: string;
  suggestion: MetadataSuggestion;
  selected: boolean;
  editing: boolean;
  draft: Draft;
  invalid: string | null;
  onSelect: (field: string, selected: boolean) => void;
  onDraft: (key: string, value: string) => void;
}

function Include({ field, selected, onSelect }: Pick<RowProps, 'field' | 'selected' | 'onSelect'>) {
  const { t } = useTranslation();
  const id = useId();
  const label = field === 'cover' ? t('suggestions.cover') : t(`metadata.fields.${field}`);
  return (
    <div className={styles.checkbox}>
      <input
        id={id}
        type="checkbox"
        checked={selected}
        onChange={(event) => {
          onSelect(field, event.target.checked);
        }}
      />
      <label htmlFor={id}>{label}</label>
    </div>
  );
}

function Editor({
  field,
  draft,
  invalid,
  onDraft,
}: Pick<RowProps, 'field' | 'draft' | 'invalid' | 'onDraft'>) {
  const { t } = useTranslation();
  const label = t(`metadata.fields.${field}`);
  const text = (
    key: string,
    props: { type?: string; placeholder?: string; ariaLabel?: string } = {},
  ) => (
    <input
      className={styles.input}
      type={props.type ?? 'text'}
      aria-label={props.ariaLabel ?? label}
      aria-invalid={invalid === key ? true : undefined}
      placeholder={props.placeholder}
      value={draft[key] ?? ''}
      onChange={(event) => {
        onDraft(key, event.target.value);
      }}
    />
  );
  switch (field) {
    case 'authors':
    case 'description':
      return (
        <>
          <textarea
            className={styles.input}
            aria-label={label}
            rows={field === 'authors' ? 3 : 6}
            value={draft[field] ?? ''}
            onChange={(event) => {
              onDraft(field, event.target.value);
            }}
          />
          <span className={styles.hint}>{t(`suggestions.editHint.${field}`)}</span>
        </>
      );
    case 'tags':
      return (
        <>
          {text('tags')}
          <span className={styles.hint}>{t('suggestions.editHint.tags')}</span>
        </>
      );
    case 'series':
      return (
        <div className={styles.row}>
          {text('series')}
          {text('seriesPosition', {
            type: 'number',
            ariaLabel: t('metadata.fields.seriesPosition'),
            placeholder: t('metadata.fields.seriesPosition'),
          })}
        </div>
      );
    case 'published':
      return text('published', { type: 'date' });
    default:
      return text(field);
  }
}

export function FieldRow({
  field,
  suggestion,
  selected,
  editing,
  draft,
  invalid,
  onSelect,
  onDraft,
}: RowProps): ReactNode {
  const { t } = useTranslation();
  if (field === 'cover') {
    return (
      <tr>
        <th scope="row">
          <Include field={field} selected={selected} onSelect={onSelect} />
        </th>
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
      <th scope="row">
        <Include field={field} selected={selected} onSelect={onSelect} />
      </th>
      <td className={current === '' ? styles.muted : undefined}>
        {current === '' ? t('suggestions.empty') : current}
      </td>
      <td className={selected ? undefined : styles.muted}>
        {editing && selected && field !== 'rating' ? (
          <Editor field={field} draft={draft} invalid={invalid} onDraft={onDraft} />
        ) : (
          display(field, suggestion.proposed)
        )}
      </td>
    </tr>
  );
}

import { useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import type { MetadataSuggestion, SuggestionEdits, SuggestionTarget } from '../api/metadata';
import styles from '../styles/ui.module.css';
import { Icon } from './Icon';
import { Card } from './Page';
import { SourceLink } from './SourceLink';
import { FieldRow } from './SuggestionFieldRow';
import { draftError, initialDraft, toEdits, type Draft } from './suggestionEdits';
import { TableWrap } from './TableWrap';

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

interface SuggestionChoice {
  fields: string[];
  values?: SuggestionEdits;
}

interface SuggestionCardProps {
  suggestion: MetadataSuggestion;
  target: SuggestionTarget;
  busy: boolean;
  applying: boolean;
  onApply: (suggestion: MetadataSuggestion, choice: SuggestionChoice) => void;
  onDismiss: (suggestion: MetadataSuggestion) => void;
}

interface SuggestionActionsProps {
  target: SuggestionTarget;
  busy: boolean;
  blocked: boolean;
  applying: boolean;
  canApply: boolean;
  partial: boolean;
  editing: boolean;
  onApply: () => void;
  onEdit: () => void;
  onDismiss: () => void;
}

function applyLabel(applying: boolean, partial: boolean, target: SuggestionTarget): string {
  if (applying) {
    return `suggestions.applying.${target}`;
  }
  return partial ? `suggestions.applySelected.${target}` : `suggestions.apply.${target}`;
}

function SuggestionActions({
  target,
  busy,
  blocked,
  applying,
  canApply,
  partial,
  editing,
  onApply,
  onEdit,
  onDismiss,
}: SuggestionActionsProps): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={styles.row}>
      <button
        type="button"
        className={styles.primary}
        disabled={busy || blocked || !canApply}
        title={blocked ? t('suggestions.fileUnsupported') : undefined}
        aria-busy={applying}
        onClick={onApply}
      >
        {applying ? (
          <span className={styles.spinner} aria-hidden="true" />
        ) : (
          <Icon name="check" size={18} />
        )}
        {t(applyLabel(applying, partial, target))}
      </button>
      <button
        type="button"
        className={styles.button}
        disabled={busy}
        aria-pressed={editing}
        onClick={onEdit}
      >
        <Icon name={editing ? 'close' : 'edit'} size={18} />
        {t(editing ? 'suggestions.cancelEdit' : 'suggestions.edit')}
      </button>
      <button type="button" className={styles.button} disabled={busy} onClick={onDismiss}>
        {t('suggestions.dismiss')}
      </button>
    </div>
  );
}

function useSuggestionDraft(suggestion: MetadataSuggestion) {
  const [selected, setSelected] = useState<string[]>(suggestion.fields);
  const [editing, setEditing] = useState(false);
  const [initial] = useState(() => initialDraft(suggestion.proposed));
  const [draft, setDraft] = useState<Draft>(initial);
  const fields = suggestion.fields.filter((field) => selected.includes(field));
  return {
    fields,
    editing,
    draft,
    invalid: editing ? draftError(draft, fields) : null,
    edited: editing ? toEdits(draft, initial, fields) : undefined,
    select: (field: string, on: boolean) => {
      setSelected((list) => (on ? [...list, field] : list.filter((item) => item !== field)));
    },
    change: (key: string, value: string) => {
      setDraft((previous) => ({ ...previous, [key]: value }));
    },
    toggleEditing: () => {
      if (editing) {
        setDraft(initial);
      }
      setEditing(!editing);
    },
  };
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
  const state = useSuggestionDraft(suggestion);
  const { fields, invalid, edited, editing, draft } = state;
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
                <FieldRow
                  key={field}
                  field={field}
                  suggestion={suggestion}
                  selected={fields.includes(field)}
                  editing={editing}
                  draft={draft}
                  invalid={invalid}
                  onSelect={state.select}
                  onDraft={state.change}
                />
              ))}
            </tbody>
          </table>
        </TableWrap>
        {invalid === null ? null : (
          <p className={styles.error} role="alert">
            {t(`metadata.invalid.${invalid}`)}
          </p>
        )}
        <SuggestionActions
          target={target}
          busy={busy}
          blocked={blocked}
          applying={applying}
          canApply={fields.length > 0 && invalid === null}
          partial={fields.length < suggestion.fields.length || edited !== undefined}
          editing={editing}
          onApply={() => {
            onApply(suggestion, edited === undefined ? { fields } : { fields, values: edited });
          }}
          onEdit={state.toggleEditing}
          onDismiss={() => {
            onDismiss(suggestion);
          }}
        />
        {blocked ? <p className={styles.hint}>{t('suggestions.fileUnsupported')}</p> : null}
      </div>
    </Card>
  );
}

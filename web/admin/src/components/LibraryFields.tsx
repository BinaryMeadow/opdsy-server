import type { ReactNode } from 'react';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { splitList } from '../api/libraries';
import type { HybridRule, LibraryKind, LibraryRequest, OrganisationMode } from '../api/types';
import styles from '../styles/ui.module.css';
import { Checkbox, Field } from './Field';
import fieldStyles from './LibraryFields.module.css';
import { Icon } from './Icon';

interface DraftProps {
  draft: LibraryRequest;
  onChange: (draft: LibraryRequest) => void;
  disabled?: boolean;
}

const MODES: readonly OrganisationMode[] = ['Filesystem', 'Managed', 'Hybrid'];

const KINDS: readonly LibraryKind[] = ['Mixed', 'Books', 'Comics', 'Audiobooks', 'Pdfs'];

const DEFAULT_TEMPLATE = '{author}/{title}';

export function emptyLibrary(): LibraryRequest {
  return {
    name: '',
    path: null,
    include: [],
    exclude: [],
    kind: 'Mixed',
    mode: 'Filesystem',
    template: null,
    incoming: null,
    rules: [],
  };
}

export function LibraryBasics({ draft, onChange, disabled = false }: DraftProps): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={styles.stack}>
      <Field label={t('library.name')}>
        {({ id, describedBy }) => (
          <input
            id={id}
            className={styles.input}
            aria-describedby={describedBy}
            required
            disabled={disabled}
            value={draft.name}
            onChange={(event) => {
              onChange({ ...draft, name: event.target.value });
            }}
          />
        )}
      </Field>
      <Field label={t('library.path')} hint={t('library.pathHint')}>
        {({ id, describedBy }) => (
          <input
            id={id}
            className={styles.input}
            aria-describedby={describedBy}
            disabled={disabled}
            spellCheck={false}
            value={draft.path ?? ''}
            onChange={(event) => {
              onChange({ ...draft, path: event.target.value === '' ? null : event.target.value });
            }}
          />
        )}
      </Field>
      <Field label={t('library.kind')} hint={t('library.kindHint')}>
        {({ id, describedBy }) => (
          <select
            id={id}
            className={styles.input}
            aria-describedby={describedBy}
            disabled={disabled}
            value={draft.kind}
            onChange={(event) => {
              onChange({ ...draft, kind: event.target.value as LibraryKind });
            }}
          >
            {KINDS.map((kind) => (
              <option key={kind} value={kind}>
                {t(`library.kinds.${kind}`)}
              </option>
            ))}
          </select>
        )}
      </Field>
      <Field label={t('library.include')} hint={t('library.globHint')}>
        {({ id, describedBy }) => (
          <textarea
            id={id}
            className={styles.input}
            aria-describedby={describedBy}
            disabled={disabled}
            spellCheck={false}
            rows={3}
            defaultValue={draft.include.join('\n')}
            onBlur={(event) => {
              onChange({ ...draft, include: splitList(event.currentTarget.value) });
            }}
          />
        )}
      </Field>
      <Field label={t('library.exclude')} hint={t('library.globHint')}>
        {({ id, describedBy }) => (
          <textarea
            id={id}
            className={styles.input}
            aria-describedby={describedBy}
            disabled={disabled}
            spellCheck={false}
            rows={3}
            defaultValue={draft.exclude.join('\n')}
            onBlur={(event) => {
              onChange({ ...draft, exclude: splitList(event.currentTarget.value) });
            }}
          />
        )}
      </Field>
    </div>
  );
}

function RuleEditor({
  rule,
  index,
  onChange,
  onRemove,
  disabled,
}: {
  rule: HybridRule;
  index: number;
  onChange: (rule: HybridRule) => void;
  onRemove: () => void;
  disabled: boolean;
}): ReactNode {
  const { t } = useTranslation();
  const text = (key: 'directory' | 'field' | 'value' | 'groupBy'): ReactNode => (
    <Field label={t(`organisation.rule.${key}`)}>
      {({ id, describedBy }) => (
        <input
          id={id}
          className={styles.input}
          aria-describedby={describedBy}
          disabled={disabled}
          spellCheck={false}
          value={rule[key] ?? ''}
          onChange={(event) => {
            onChange({ ...rule, [key]: event.target.value === '' ? null : event.target.value });
          }}
        />
      )}
    </Field>
  );
  return (
    <fieldset className={fieldStyles.rule}>
      <legend>{t('organisation.rule.title', { number: index + 1 })}</legend>
      <div className={fieldStyles.ruleGrid}>
        {text('directory')}
        {text('field')}
        {text('value')}
        {text('groupBy')}
      </div>
      <div className={styles.row}>
        <Checkbox
          label={t('organisation.rule.flatten')}
          checked={rule.flatten}
          disabled={disabled}
          onChange={(flatten) => {
            onChange({ ...rule, flatten });
          }}
        />
        <button type="button" className={styles.button} disabled={disabled} onClick={onRemove}>
          {t('organisation.rule.remove', { number: index + 1 })}
        </button>
      </div>
    </fieldset>
  );
}

export function OrganisationFields({ draft, onChange, disabled = false }: DraftProps): ReactNode {
  const { t } = useTranslation();
  const name = useId();
  const updateRule = (index: number, rule: HybridRule): void => {
    onChange({ ...draft, rules: draft.rules.map((item, i) => (i === index ? rule : item)) });
  };
  return (
    <div className={styles.stack}>
      <fieldset className={fieldStyles.modes}>
        <legend className={styles.label}>{t('organisation.mode')}</legend>
        {MODES.map((mode) => (
          <label key={mode} className={fieldStyles.mode}>
            <input
              type="radio"
              name={name}
              value={mode}
              checked={draft.mode === mode}
              disabled={disabled}
              onChange={() => {
                onChange({
                  ...draft,
                  mode,
                  template:
                    mode === 'Filesystem' ? draft.template : (draft.template ?? DEFAULT_TEMPLATE),
                });
              }}
            />
            <span className={styles.stack}>
              <span className={styles.label}>{t(`organisation.modes.${mode}.title`)}</span>
              <span className={styles.hint}>{t(`organisation.modes.${mode}.description`)}</span>
            </span>
          </label>
        ))}
      </fieldset>
      {draft.mode === 'Filesystem' ? null : (
        <>
          <Field label={t('organisation.template')} hint={t('organisation.templateHint')}>
            {({ id, describedBy }) => (
              <input
                id={id}
                className={styles.input}
                aria-describedby={describedBy}
                disabled={disabled}
                spellCheck={false}
                value={draft.template ?? ''}
                onChange={(event) => {
                  onChange({
                    ...draft,
                    template: event.target.value === '' ? null : event.target.value,
                  });
                }}
              />
            )}
          </Field>
          <Field label={t('organisation.incoming')} hint={t('organisation.incomingHint')}>
            {({ id, describedBy }) => (
              <input
                id={id}
                className={styles.input}
                aria-describedby={describedBy}
                disabled={disabled}
                spellCheck={false}
                value={draft.incoming ?? ''}
                onChange={(event) => {
                  onChange({
                    ...draft,
                    incoming: event.target.value === '' ? null : event.target.value,
                  });
                }}
              />
            )}
          </Field>
        </>
      )}
      {draft.mode === 'Hybrid' ? (
        <div className={styles.stack}>
          {draft.rules.map((rule, index) => (
            <RuleEditor
              key={index}
              rule={rule}
              index={index}
              disabled={disabled}
              onChange={(next) => {
                updateRule(index, next);
              }}
              onRemove={() => {
                onChange({ ...draft, rules: draft.rules.filter((_rule, i) => i !== index) });
              }}
            />
          ))}
          <div>
            <button
              type="button"
              className={styles.button}
              disabled={disabled}
              onClick={() => {
                onChange({
                  ...draft,
                  rules: [
                    ...draft.rules,
                    { directory: null, field: null, value: null, groupBy: null, flatten: false },
                  ],
                });
              }}
            >
              <Icon name="plus" size={18} />
              {t('organisation.rule.add')}
            </button>
          </div>
        </div>
      ) : null}
    </div>
  );
}

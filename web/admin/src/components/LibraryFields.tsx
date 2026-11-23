import type { ReactNode } from 'react';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { splitList } from '../api/libraries';
import type { HybridRule, LibraryKind, LibraryRequest, OrganisationMode } from '../api/types';
import styles from '../styles/ui.module.css';
import { Checkbox, Field, NullableTextField } from './Field';
import fieldStyles from './LibraryFields.module.css';
import { FallbackTemplates } from './FallbackTemplates';
import { Icon } from './Icon';
import { IncomingField } from './IncomingField';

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
    fallbackTemplates: [],
    rules: [],
    incoming: null,
    skipSubfolderMatching: false,
    excludeFromAuthors: false,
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
      <NullableTextField
        label={t('library.path')}
        hint={t('library.pathHint')}
        info={t('info.libraryPath')}
        disabled={disabled}
        value={draft.path}
        onChange={(path) => {
          onChange({ ...draft, path });
        }}
      />
      <IncomingField draft={draft} onChange={onChange} disabled={disabled} />
      <Field label={t('library.kind')} hint={t('library.kindHint')} info={t('info.libraryKind')}>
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
      <Field label={t('library.include')} hint={t('library.globHint')} info={t('info.globs')}>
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
      <Field label={t('library.exclude')} hint={t('library.globHint')} info={t('info.globs')}>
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
      <Checkbox
        label={t('library.skipSubfolderMatching')}
        hint={t('library.skipSubfolderMatchingHint')}
        checked={draft.skipSubfolderMatching}
        disabled={disabled}
        onChange={(skipSubfolderMatching) => {
          onChange({ ...draft, skipSubfolderMatching });
        }}
      />
      <Checkbox
        label={t('library.excludeFromAuthors')}
        hint={t('library.excludeFromAuthorsHint')}
        checked={draft.excludeFromAuthors}
        disabled={disabled}
        onChange={(excludeFromAuthors) => {
          onChange({ ...draft, excludeFromAuthors });
        }}
      />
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
    <NullableTextField
      label={t(`organisation.rule.${key}`)}
      disabled={disabled}
      value={rule[key]}
      onChange={(value) => {
        onChange({ ...rule, [key]: value });
      }}
    />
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

function ModePicker({ draft, onChange, disabled = false }: DraftProps): ReactNode {
  const { t } = useTranslation();
  const name = useId();
  return (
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
  );
}

function TemplateFields({ draft, onChange, disabled = false }: DraftProps): ReactNode {
  const { t } = useTranslation();
  return (
    <>
      <NullableTextField
        label={t('organisation.template')}
        hint={t('organisation.templateHint')}
        info={t('info.template')}
        disabled={disabled}
        value={draft.template}
        onChange={(template) => {
          onChange({ ...draft, template });
        }}
      />
      {draft.mode === 'Managed' ? (
        <FallbackTemplates draft={draft} onChange={onChange} disabled={disabled} />
      ) : null}
    </>
  );
}

function HybridRules({ draft, onChange, disabled = false }: DraftProps): ReactNode {
  const { t } = useTranslation();
  const updateRule = (index: number, rule: HybridRule): void => {
    onChange({ ...draft, rules: draft.rules.map((item, i) => (i === index ? rule : item)) });
  };
  return (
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
  );
}

export function OrganisationFields({ draft, onChange, disabled = false }: DraftProps): ReactNode {
  return (
    <div className={styles.stack}>
      <ModePicker draft={draft} onChange={onChange} disabled={disabled} />
      {draft.mode === 'Filesystem' ? null : (
        <TemplateFields draft={draft} onChange={onChange} disabled={disabled} />
      )}
      {draft.mode === 'Hybrid' ? (
        <HybridRules draft={draft} onChange={onChange} disabled={disabled} />
      ) : null}
    </div>
  );
}

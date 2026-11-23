import type { ReactNode } from 'react';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useLibraries } from '../api/libraries';
import type { SuggestionFilter, SuggestionTarget } from '../api/metadata';
import {
  useApplyAllSuggestions,
  useApplySuggestion,
  useDismissSuggestion,
  useMetadataSettings,
  useSuggestions,
} from '../api/metadata';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { EmptyState } from '../components/EmptyState';
import { ErrorMessage, QueryState, Status } from '../components/Feedback';
import { Field } from '../components/Field';
import { formatNumber } from '../components/format';
import { Icon } from '../components/Icon';
import { LibraryPicker } from '../components/LibraryPicker';
import { MetadataSettingsCard, SuggestionScanCard } from '../components/MetadataScanCards';
import { Card, Page } from '../components/Page';
import { Pager } from '../components/Pager';
import { percent, SuggestionCard } from '../components/SuggestionCard';
import styles from '../styles/ui.module.css';

const TAKE = 20;
const SCORES = [0.5, 0.7, 0.85, 0.95] as const;
const TARGETS: readonly SuggestionTarget[] = ['server', 'file'];

interface ToolbarProps {
  filter: SuggestionFilter;
  target: SuggestionTarget;
  total: number;
  onFilter: (filter: SuggestionFilter) => void;
  onTarget: (target: SuggestionTarget) => void;
  onApplyAll: () => void;
}

function Toolbar({
  filter,
  target,
  total,
  onFilter,
  onTarget,
  onApplyAll,
}: ToolbarProps): ReactNode {
  const { t } = useTranslation();
  const libraries = useLibraries();
  return (
    <div className={styles.stack}>
      <div className={styles.grid}>
        <LibraryPicker
          libraries={libraries.data ?? []}
          value={filter.libraryId}
          onChange={(libraryId) => {
            onFilter({ ...filter, libraryId });
          }}
          allowAll
        />
        <Field label={t('suggestions.minScore')}>
          {({ id }) => (
            <select
              id={id}
              className={styles.input}
              value={String(filter.minScore)}
              onChange={(event) => {
                onFilter({ ...filter, minScore: Number(event.target.value) });
              }}
            >
              {SCORES.map((score) => (
                <option key={score} value={String(score)}>
                  {t('suggestions.atLeast', { value: percent(score) })}
                </option>
              ))}
            </select>
          )}
        </Field>
      </div>
      <div className={styles.tabs} role="group" aria-label={t('suggestions.target')}>
        {TARGETS.map((item) => (
          <button
            key={item}
            type="button"
            className={styles.tab}
            aria-pressed={target === item}
            onClick={() => {
              onTarget(item);
            }}
          >
            {t(`suggestions.targets.${item}`)}
          </button>
        ))}
      </div>
      <p className={styles.muted}>{t(`suggestions.targetHelp.${target}`)}</p>
      <div className={styles.row}>
        <button type="button" className={styles.button} disabled={total === 0} onClick={onApplyAll}>
          <Icon name="sparkle" size={18} />
          {t('suggestions.applyAll', { count: total, value: percent(filter.minScore) })}
        </button>
      </div>
    </div>
  );
}

function useSuggestionActions() {
  const { t } = useTranslation();
  const apply = useApplySuggestion();
  const dismiss = useDismissSuggestion();
  const applyAll = useApplyAllSuggestions();
  const error = apply.error ?? dismiss.error ?? applyAll.error;
  let message: string | null = null;
  if (applyAll.isPending) {
    message = t('suggestions.applyingAll');
  } else if (apply.isPending) {
    message = t(`suggestions.applyingStatus.${apply.variables.target}`);
  } else if (applyAll.isSuccess) {
    message = t('suggestions.bulkDone', { ...applyAll.data });
  } else if (apply.isSuccess) {
    message = t('suggestions.applied');
  }
  return {
    apply,
    dismiss,
    applyAll,
    error,
    message,
    busy: apply.isPending || dismiss.isPending || applyAll.isPending,
    applyingId: apply.isPending ? apply.variables.id : null,
  };
}

function SuggestionList({ enabled }: { enabled: boolean }): ReactNode {
  const { t } = useTranslation();
  const [filter, setFilter] = useState<SuggestionFilter>({ libraryId: null, minScore: 0.7 });
  const [target, setTarget] = useState<SuggestionTarget>('server');
  const [skip, setSkip] = useState(0);
  const [confirming, setConfirming] = useState(false);
  const suggestions = useSuggestions(filter, skip, TAKE);
  const actions = useSuggestionActions();
  return (
    <Card
      title={t('suggestions.listTitle')}
      icon="sparkle"
      actions={
        suggestions.data === undefined ? undefined : (
          <span className={styles.badgeAccent} data-testid="suggestion-count">
            {t('suggestions.count', {
              count: suggestions.data.total,
              formatted: formatNumber(suggestions.data.total),
            })}
          </span>
        )
      }
    >
      <div className={styles.stack}>
        <Toolbar
          filter={filter}
          target={target}
          total={suggestions.data?.total ?? 0}
          onFilter={(next) => {
            setFilter(next);
            setSkip(0);
          }}
          onTarget={setTarget}
          onApplyAll={() => {
            setConfirming(true);
          }}
        />
        {actions.error === null ? null : <ErrorMessage error={actions.error} />}
        <Status tone="success" message={actions.message} />
        <QueryState query={suggestions}>
          {(page) =>
            page.items.length === 0 ? (
              <EmptyState
                icon="sparkle"
                title={t('suggestions.emptyTitle')}
                message={t(enabled ? 'suggestions.emptyMessage' : 'suggestions.scan.disabled')}
              />
            ) : (
              <>
                {page.items.map((suggestion) => (
                  <SuggestionCard
                    key={suggestion.id}
                    suggestion={suggestion}
                    target={target}
                    busy={actions.busy}
                    applying={actions.applyingId === suggestion.id}
                    onApply={(item, choice) => {
                      actions.apply.mutate({ id: item.id, target, ...choice });
                    }}
                    onDismiss={(item) => {
                      actions.dismiss.mutate(item.id);
                    }}
                  />
                ))}
                <Pager total={page.total} skip={skip} take={TAKE} onChange={setSkip} />
              </>
            )
          }
        </QueryState>
      </div>
      <ConfirmDialog
        open={confirming}
        title={t('suggestions.bulkTitle')}
        message={t(`suggestions.bulkMessage.${target}`, {
          count: suggestions.data?.total ?? 0,
          value: percent(filter.minScore),
        })}
        confirmLabel={t('suggestions.bulkConfirm')}
        destructive={target === 'file'}
        busy={actions.applyAll.isPending}
        onCancel={() => {
          setConfirming(false);
        }}
        onConfirm={() => {
          actions.applyAll.mutate({ ...filter, target });
          setConfirming(false);
          setSkip(0);
        }}
      />
    </Card>
  );
}

export function MetadataSuggestionsPage(): ReactNode {
  const { t } = useTranslation();
  const settings = useMetadataSettings();
  const enabled =
    settings.data !== undefined &&
    settings.data.allowedByConfiguration &&
    settings.data.enabled &&
    settings.data.providers.some((p) => p.enabled && p.ready);
  return (
    <Page icon="sparkle" title={t('suggestions.title')} description={t('suggestions.description')}>
      <QueryState query={settings}>
        {(value) => <MetadataSettingsCard settings={value} />}
      </QueryState>
      <SuggestionScanCard enabled={enabled} />
      <SuggestionList enabled={enabled} />
    </Page>
  );
}

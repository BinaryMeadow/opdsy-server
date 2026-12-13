import type { FormEvent, ReactNode } from 'react';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { MatchCandidate } from '../api/metadata';
import { candidateCover, matchChanges, useApplyMatch, useMatchSearch } from '../api/metadata';
import { ErrorMessage } from '../components/Feedback';
import dialogStyles from '../components/ConfirmDialog.module.css';
import { cx } from '../components/format';
import { Icon } from '../components/Icon';
import { SourceLink } from '../components/SourceLink';
import { useModal } from '../hooks/useModal';
import ui from '../styles/ui.module.css';
import styles from './fixMatch.module.css';

interface FixMatchProps {
  publicationId: number;
  title: string;
  author: string | null;
  triggerClassName?: string | undefined;
  onApplied?: (() => void) | undefined;
}

function Thumb({ src }: { src: string | null }): ReactNode {
  const [failed, setFailed] = useState(false);
  return (
    <span className={styles.thumb}>
      {src === null || failed ? (
        <Icon name="book" size={24} />
      ) : (
        <img
          src={src}
          alt=""
          loading="lazy"
          onError={() => {
            setFailed(true);
          }}
        />
      )}
    </span>
  );
}

function CandidateRow({
  publicationId,
  candidate,
  busy,
  onUse,
}: {
  publicationId: number;
  candidate: MatchCandidate;
  busy: boolean;
  onUse: (candidate: MatchCandidate) => void;
}): ReactNode {
  const { t } = useTranslation();
  const values = candidate.values;
  const cover = candidateCover(publicationId, candidate);
  const changes = matchChanges(candidate);
  const count = changes.fields.length + (changes.includeCover ? 1 : 0);
  const year = values.published?.slice(0, 4) ?? null;
  const facts = [values.authors.join(', '), year, candidate.providerName].filter(
    (part) => part !== null && part !== '',
  );
  return (
    <li className={styles.result}>
      <Thumb src={cover} />
      <span className={styles.body}>
        <span className={styles.name}>
          {values.title ?? t('library.fixMatch.untitled')}
          {values.series === null ? null : (
            <span className={ui.muted}>
              {values.seriesPosition === null
                ? values.series
                : t('library.seriesPosition', {
                    name: values.series,
                    position: values.seriesPosition,
                  })}
            </span>
          )}
        </span>
        <span className={ui.muted}>{facts.join(' · ')}</span>
        <SourceLink
          url={candidate.sourceUrl}
          provider={candidate.providerName}
          className={styles.source}
        />
        <span className={styles.score}>
          {t('library.fixMatch.score', { percent: Math.round(candidate.score * 100) })}
        </span>
      </span>
      <button
        type="button"
        className={ui.primary}
        disabled={busy || count === 0}
        onClick={() => {
          onUse(candidate);
        }}
      >
        {count === 0 ? t('library.fixMatch.matches') : t('library.fixMatch.use')}
      </button>
    </li>
  );
}

function Results({
  publicationId,
  candidates,
  busy,
  onUse,
}: {
  publicationId: number;
  candidates: MatchCandidate[];
  busy: boolean;
  onUse: (candidate: MatchCandidate) => void;
}): ReactNode {
  const { t } = useTranslation();
  if (candidates.length === 0) {
    return <p className={ui.muted}>{t('library.fixMatch.none')}</p>;
  }
  return (
    <ul className={styles.results}>
      {candidates.map((candidate) => (
        <CandidateRow
          key={`${candidate.provider}:${candidate.candidateId}`}
          publicationId={publicationId}
          candidate={candidate}
          busy={busy}
          onUse={onUse}
        />
      ))}
    </ul>
  );
}

type SearchState = ReturnType<typeof useMatchSearch>;

interface SearchFormProps {
  query: string;
  busy: boolean;
  onQuery: (value: string) => void;
  onSubmit: () => void;
}

function SearchForm({ query, busy, onQuery, onSubmit }: SearchFormProps): ReactNode {
  const { t } = useTranslation();
  return (
    <form
      className={styles.form}
      role="search"
      onSubmit={(event: FormEvent) => {
        event.preventDefault();
        onSubmit();
      }}
    >
      <input
        className={ui.input}
        type="search"
        value={query}
        aria-label={t('library.fixMatch.query')}
        onChange={(event) => {
          onQuery(event.target.value);
        }}
      />
      <button type="submit" className={ui.primary} disabled={busy}>
        <Icon name="search" size={18} />
        {t('library.fixMatch.search')}
      </button>
    </form>
  );
}

function SearchOutcome({
  search,
  busy,
  onUse,
}: {
  search: SearchState;
  busy: boolean;
  onUse: (candidate: MatchCandidate) => void;
}): ReactNode {
  const { t } = useTranslation();
  if (search.isPending) {
    return <p className={ui.muted}>{t('library.fixMatch.searching')}</p>;
  }
  if (search.isError) {
    return (
      <div className={ui.stack}>
        <ErrorMessage error={search.error} />
        <a href="/admin/metadata">{t('library.fixMatch.settings')}</a>
      </div>
    );
  }
  return search.data === undefined ? null : (
    <Results
      publicationId={search.data.publicationId}
      candidates={search.data.candidates}
      busy={busy}
      onUse={onUse}
    />
  );
}

function DialogHeader({ id, onClose }: { id: string; onClose: () => void }): ReactNode {
  const { t } = useTranslation();
  return (
    <div className={styles.header}>
      <h2 id={`${id}-title`}>{t('library.fixMatch.title')}</h2>
      <button type="button" className={ui.button} aria-label={t('common.close')} onClick={onClose}>
        <Icon name="close" size={18} />
      </button>
    </div>
  );
}

export function FixMatch({
  publicationId,
  title,
  author,
  triggerClassName,
  onApplied,
}: FixMatchProps): ReactNode {
  const { t } = useTranslation();
  const id = useId();
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState('');
  const search = useMatchSearch(publicationId);
  const apply = useApplyMatch(publicationId);
  const ref = useModal(open);
  const close = (): void => {
    setOpen(false);
  };
  const start = (): void => {
    setQuery([title, author].filter((part) => part !== null && part !== '').join(' '));
    apply.reset();
    search.mutate('');
    setOpen(true);
  };
  const use = (candidate: MatchCandidate): void => {
    apply.mutate(matchChanges(candidate), {
      onSuccess: () => {
        close();
        onApplied?.();
      },
    });
  };

  return (
    <>
      <button type="button" className={triggerClassName ?? ui.button} onClick={start}>
        <Icon name="search" size={18} />
        <span>{t('library.fixMatch.open')}</span>
      </button>
      <dialog
        ref={ref}
        className={cx(dialogStyles.dialog, styles.wide)}
        aria-labelledby={`${id}-title`}
        onCancel={(event) => {
          event.preventDefault();
          close();
        }}
      >
        {open ? (
          <div className={ui.stack}>
            <DialogHeader id={id} onClose={close} />
            <p className={ui.muted}>{t('library.fixMatch.description')}</p>
            <SearchForm
              query={query}
              busy={search.isPending}
              onQuery={setQuery}
              onSubmit={() => {
                search.mutate(query);
              }}
            />
            <SearchOutcome search={search} busy={apply.isPending} onUse={use} />
            {apply.isError ? <ErrorMessage error={apply.error} /> : null}
          </div>
        ) : null}
      </dialog>
    </>
  );
}

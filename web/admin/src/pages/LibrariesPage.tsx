import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useLibraries, useReorderLibraries, useStartScan } from '../api/libraries';
import type { LibrarySummary } from '../api/types';
import { ScanNowButton } from '../components/ActionButtons';
import { EmptyState } from '../components/EmptyState';
import { ErrorMessage, QueryState } from '../components/Feedback';
import { formatNumber } from '../components/format';
import { LibraryStatus } from '../components/LibraryStatus';
import { Page } from '../components/Page';
import styles from '../styles/ui.module.css';
import { Icon } from '../components/Icon';
import { libraryKindIcon } from '../components/navigation';
import { moveItem } from './collectionOrder';

function AddLibraryLink(): ReactNode {
  const { t } = useTranslation();
  return (
    <Link className={styles.primary} to="/libraries/new">
      <Icon name="plus" size={18} />
      {t('libraries.add')}
    </Link>
  );
}

function LibraryDetails({ library }: { library: LibrarySummary }): ReactNode {
  const { t } = useTranslation();
  return (
    <dl className={styles.definitions}>
      <dt>{t('library.root')}</dt>
      <dd>
        <code>{library.rootPath}</code>
      </dd>
      <dt>{t('library.kind')}</dt>
      <dd>{t(`library.kinds.${library.kind}`)}</dd>
      <dt>{t('organisation.mode')}</dt>
      <dd>{t(`organisation.modes.${library.mode}.title`)}</dd>
      <dt>{t('library.access')}</dt>
      <dd>
        {library.allowAnonymous ? t('library.anonymousAllowed') : null}
        {!library.allowAnonymous && library.restricted ? t('library.restrictedAccess') : null}
        {!library.allowAnonymous && !library.restricted ? t('library.allUsers') : null}
      </dd>
      <dt>{t('library.counts.publications')}</dt>
      <dd>{formatNumber(library.counts.publications)}</dd>
    </dl>
  );
}

interface MoveButtonsProps {
  name: string;
  first: boolean;
  last: boolean;
  busy: boolean;
  onMove: (step: number) => void;
}

function MoveButtons({ name, first, last, busy, onMove }: MoveButtonsProps): ReactNode {
  const { t } = useTranslation();
  return (
    <span className={styles.pushRight}>
      <button
        type="button"
        className={styles.ghost}
        disabled={busy || first}
        aria-label={t('libraries.moveEarlier', { name })}
        title={t('libraries.moveEarlier', { name })}
        onClick={() => {
          onMove(-1);
        }}
      >
        <Icon name="sort-ascending" size={18} />
      </button>
      <button
        type="button"
        className={styles.ghost}
        disabled={busy || last}
        aria-label={t('libraries.moveLater', { name })}
        title={t('libraries.moveLater', { name })}
        onClick={() => {
          onMove(1);
        }}
      >
        <Icon name="sort-descending" size={18} />
      </button>
    </span>
  );
}

interface LibraryCardProps {
  library: LibrarySummary;
  index: number;
  count: number;
  scanBusy: boolean;
  moveBusy: boolean;
  onScan: () => void;
  onMove: (step: number) => void;
}

function LibraryCard({
  library,
  index,
  count,
  scanBusy,
  moveBusy,
  onScan,
  onMove,
}: LibraryCardProps): ReactNode {
  const { t } = useTranslation();
  return (
    <li className={styles.card} data-testid="library-card">
      <div className={styles.cardHeader}>
        <div className={styles.cardTitle}>
          <span className={styles.iconChip} data-testid="library-kind-icon">
            <Icon name={libraryKindIcon(library.kind)} size={20} />
          </span>
          <h2>{library.name}</h2>
        </div>
        <LibraryStatus library={library} />
      </div>
      <LibraryDetails library={library} />
      <div className={styles.row}>
        <Link
          className={styles.button}
          to={`/libraries/${String(library.id)}`}
          aria-label={t('libraries.manageNamed', { name: library.name })}
        >
          <Icon name="edit" size={18} />
          {t('libraries.manage')}
        </Link>
        <ScanNowButton
          name={library.name}
          disabled={library.scanning || library.queued || scanBusy}
          onScan={onScan}
        />
        {count > 1 ? (
          <MoveButtons
            name={library.name}
            first={index === 0}
            last={index === count - 1}
            busy={moveBusy}
            onMove={onMove}
          />
        ) : null}
      </div>
    </li>
  );
}

interface LibraryListProps {
  items: LibrarySummary[];
  scan: ReturnType<typeof useStartScan>;
  reorder: ReturnType<typeof useReorderLibraries>;
}

function LibraryList({ items, scan, reorder }: LibraryListProps): ReactNode {
  const { t } = useTranslation();
  return (
    <>
      {items.length > 1 ? <p className={styles.muted}>{t('libraries.orderHint')}</p> : null}
      <ul className={styles.grid}>
        {items.map((library, index) => (
          <LibraryCard
            key={library.id}
            library={library}
            index={index}
            count={items.length}
            scanBusy={scan.isPending}
            moveBusy={reorder.isPending}
            onScan={() => {
              scan.mutate(library.id);
            }}
            onMove={(step) => {
              reorder.mutate(moveItem(items, index, index + step));
            }}
          />
        ))}
      </ul>
    </>
  );
}

export function LibrariesPage(): ReactNode {
  const { t } = useTranslation();
  const libraries = useLibraries();
  const scan = useStartScan();
  const reorder = useReorderLibraries();
  return (
    <Page
      title={t('libraries.title')}
      icon="library"
      description={t('libraries.description')}
      actions={<AddLibraryLink />}
    >
      {scan.isError ? <ErrorMessage error={scan.error} /> : null}
      {reorder.isError ? <ErrorMessage error={reorder.error} /> : null}
      <p className={styles.muted}>
        {t('libraries.oneCatalogue')} <Link to="/settings">{t('libraries.oneCatalogueLink')}</Link>
      </p>
      <QueryState query={libraries}>
        {(items) =>
          items.length === 0 ? (
            <EmptyState icon="library" title={t('libraries.empty')} action={<AddLibraryLink />} />
          ) : (
            <LibraryList items={items} scan={scan} reorder={reorder} />
          )
        }
      </QueryState>
    </Page>
  );
}

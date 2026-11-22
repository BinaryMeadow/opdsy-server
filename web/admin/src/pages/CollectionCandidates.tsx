import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { PublicationListItem } from '../api/types';
import { Icon } from '../components/Icon';
import { TableWrap } from '../components/TableWrap';
import styles from '../styles/ui.module.css';

interface CandidatesProps {
  items: readonly PublicationListItem[];
  members: ReadonlySet<number>;
  selected: ReadonlySet<number>;
  busy: boolean;
  onSelect: (ids: readonly number[], checked: boolean) => void;
  onAdd: (item: PublicationListItem) => void;
}

export function CollectionCandidates({
  items,
  members,
  selected,
  busy,
  onSelect,
  onAdd,
}: CandidatesProps): ReactNode {
  const { t } = useTranslation();
  const open = items.filter((item) => !members.has(item.id)).map((item) => item.id);
  const allSelected = open.length > 0 && open.every((id) => selected.has(id));
  return (
    <TableWrap label={t('collections.addBooks')}>
      <table className={styles.table} data-testid="collection-candidates">
        <caption className={styles.visuallyHidden}>{t('collections.addBooks')}</caption>
        <thead>
          <tr>
            <th scope="col">
              <input
                type="checkbox"
                aria-label={t('collections.selectPage')}
                checked={allSelected}
                disabled={open.length === 0}
                onChange={(event) => {
                  onSelect(open, event.target.checked);
                }}
              />
            </th>
            <th scope="col">{t('publications.titleColumn')}</th>
            <th scope="col">{t('publications.authors')}</th>
            <th scope="col">
              <span className={styles.visuallyHidden}>{t('collections.addBooks')}</span>
            </th>
          </tr>
        </thead>
        <tbody>
          {items.map((item) => {
            const member = members.has(item.id);
            return (
              <tr key={item.id}>
                <td>
                  <input
                    type="checkbox"
                    aria-label={t('collections.selectBook', { title: item.title })}
                    checked={member || selected.has(item.id)}
                    disabled={member}
                    onChange={(event) => {
                      onSelect([item.id], event.target.checked);
                    }}
                  />
                </td>
                <td>{item.title}</td>
                <td>{item.authors ?? ''}</td>
                <td>
                  {member ? (
                    <span className={styles.badgeSuccess}>{t('collections.inCollection')}</span>
                  ) : (
                    <button
                      type="button"
                      className={styles.button}
                      disabled={busy}
                      aria-label={t('collections.addNamed', { title: item.title })}
                      onClick={() => {
                        onAdd(item);
                      }}
                    >
                      <Icon name="plus" size={16} />
                      {t('collections.addBook')}
                    </button>
                  )}
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </TableWrap>
  );
}

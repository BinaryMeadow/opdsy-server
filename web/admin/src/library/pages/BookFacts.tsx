import type { TFunction } from 'i18next';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { formatDate, formatDuration, formatNumber } from '../../components/format';
import styles from '../book.module.css';
import { formatLabels } from '../formats';
import type { WebPublicationDetail } from '../types';

function languageName(code: string, locale: string): string {
  try {
    return new Intl.DisplayNames([locale], { type: 'language' }).of(code) ?? code;
  } catch {
    return code;
  }
}

function pageCount(detail: WebPublicationDetail, t: TFunction): string | null {
  if (detail.numberOfPages !== null) {
    return formatNumber(detail.numberOfPages);
  }
  return detail.estimatedPages === null
    ? null
    : t('library.book.estimatedPages', { pages: formatNumber(detail.estimatedPages) });
}

export function BookColophon({ detail }: { detail: WebPublicationDetail }): ReactNode {
  const { t, i18n } = useTranslation();
  const card = detail.card;
  const rows: [string, string][] = [];
  const push = (label: string, value: string | null): void => {
    if (value !== null && value !== '') {
      rows.push([label, value]);
    }
  };
  push(t('library.book.pages'), pageCount(detail, t));
  push(
    t('library.book.duration'),
    detail.duration === null ? null : formatDuration(detail.duration),
  );
  push(t('library.book.published'), card.published === null ? null : formatDate(card.published));
  push(
    t('library.book.language'),
    card.language === null ? null : languageName(card.language, i18n.language),
  );
  push(t('library.book.publisher'), detail.publisher);
  push(t('library.book.added'), formatDate(card.added));
  return (
    <dl className={styles.colophon} aria-label={t('library.book.details')}>
      {rows.map(([label, value]) => (
        <div key={label}>
          <dt>{label}</dt>
          <dd>{value}</dd>
        </div>
      ))}
    </dl>
  );
}

export function BookCredits({ detail }: { detail: WebPublicationDetail }): ReactNode {
  const { t } = useTranslation();
  const roles: Record<string, string> = {
    translator: t('library.roles.translator'),
    illustrator: t('library.roles.illustrator'),
    narrator: t('library.roles.narrator'),
    editor: t('library.roles.editor'),
    artist: t('library.roles.artist'),
    colorist: t('library.roles.colourist'),
    letterer: t('library.roles.letterer'),
    penciler: t('library.roles.penciller'),
    inker: t('library.roles.inker'),
    contributor: t('library.roles.contributor'),
  };
  const byRole = new Map<string, WebPublicationDetail['contributors']>();
  for (const person of detail.contributors) {
    if (person.role !== 'author') {
      byRole.set(person.role, [...(byRole.get(person.role) ?? []), person]);
    }
  }
  const formats = formatLabels(detail.card.formats);
  return (
    <dl className={styles.credits}>
      {[...byRole].map(([role, people]) => (
        <div key={role}>
          <dt className={styles.role}>
            {role === 'contributor' && people.length > 1
              ? t('library.roles.contributors')
              : (roles[role] ?? role)}
          </dt>
          <dd>
            {people.map((person, index) => (
              <span key={person.id}>
                {index > 0 ? ', ' : null}
                <Link to={`/authors/${String(person.id)}`}>{person.name}</Link>
              </span>
            ))}
          </dd>
        </div>
      ))}
      {formats === '' ? null : (
        <div>
          <dt>{t('library.book.format')}</dt>
          <dd>{formats}</dd>
        </div>
      )}
    </dl>
  );
}

export function BookTags({ detail }: { detail: WebPublicationDetail }): ReactNode {
  const { t } = useTranslation();
  if (detail.tags.length === 0) {
    return null;
  }
  return (
    <ul className={styles.tags} aria-label={t('library.book.tags')}>
      {detail.tags.map((tag) => (
        <li key={tag.id}>
          <Link to={`/browse?tag=${String(tag.id)}`}>{tag.name}</Link>
        </li>
      ))}
    </ul>
  );
}

import type { ReactNode } from 'react';
import { useCallback, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { cx } from '../../components/format';
import { Icon } from '../../components/Icon';
import ui from '../../styles/ui.module.css';
import styles from '../readers/reader.module.css';
import tools from '../readers/tools.module.css';
import { useEscape, useReturnFocus } from '../readers/useEscape';
import css from './annotations.module.css';
import { cfiSpine } from './cfi';
import type { HighlightColour, WebAnnotation } from './model';
import { HIGHLIGHT_COLOURS } from './model';

const SWATCHES: Record<HighlightColour, string | undefined> = {
  yellow: css.yellow,
  green: css.green,
  blue: css.blue,
  pink: css.pink,
  orange: css.orange,
};

function useColourLabels(): Record<HighlightColour, string> {
  const { t } = useTranslation();
  return {
    yellow: t('library.reader.colourYellow'),
    green: t('library.reader.colourGreen'),
    blue: t('library.reader.colourBlue'),
    pink: t('library.reader.colourPink'),
    orange: t('library.reader.colourOrange'),
  };
}

interface HeaderProps {
  title: string;
  closeLabel: string;
  onClose: () => void;
}

function PanelHeader({ title, closeLabel, onClose }: HeaderProps): ReactNode {
  return (
    <div className={styles.tocHeader}>
      <h2>{title}</h2>
      <button type="button" className={styles.tool} aria-label={closeLabel} onClick={onClose}>
        <Icon name="close" size={18} />
      </button>
    </div>
  );
}

interface EditorProps {
  annotation: WebAnnotation;
  onSave: (annotation: WebAnnotation) => void;
  onDelete: (annotation: WebAnnotation) => void;
  onClose: () => void;
}

export function AnnotationEditor({
  annotation,
  onSave,
  onDelete,
  onClose,
}: EditorProps): ReactNode {
  const { t } = useTranslation();
  const labels = useColourLabels();
  const noteId = useId();
  const [note, setNote] = useState(annotation.note);
  const field = useRef<HTMLTextAreaElement>(null);
  const focusNote = useCallback(() => {
    field.current?.focus();
  }, []);
  useReturnFocus();
  useEscape(onClose, focusNote);
  return (
    <aside
      className={cx(styles.toc, tools.definitionPanel)}
      aria-label={t('library.reader.highlight')}
    >
      <PanelHeader
        title={t('library.reader.highlight')}
        closeLabel={t('library.reader.closeHighlight')}
        onClose={onClose}
      />
      <div className={css.editor}>
        <blockquote className={cx(css.quote, SWATCHES[annotation.colour])}>
          {annotation.text}
        </blockquote>
        <div className={css.swatches} role="group" aria-label={t('library.reader.colour')}>
          {HIGHLIGHT_COLOURS.map((colour) => (
            <button
              key={colour}
              type="button"
              className={cx(css.swatch, SWATCHES[colour])}
              aria-pressed={annotation.colour === colour}
              aria-label={labels[colour]}
              title={labels[colour]}
              onClick={() => {
                onSave({ ...annotation, colour, note });
              }}
            />
          ))}
        </div>
        <label className={css.label} htmlFor={noteId}>
          {t('library.reader.note')}
        </label>
        <textarea
          ref={field}
          id={noteId}
          className={cx(ui.input, css.note)}
          value={note}
          maxLength={10000}
          rows={6}
          onChange={(event) => {
            setNote(event.target.value);
          }}
        />
        <div className={css.actions}>
          <button
            type="button"
            className={ui.primary}
            disabled={note.trim() === annotation.note.trim()}
            onClick={() => {
              onSave({ ...annotation, note });
            }}
          >
            {t('library.reader.saveNote')}
          </button>
          <button
            type="button"
            className={ui.danger}
            onClick={() => {
              onDelete(annotation);
            }}
          >
            {t('library.reader.deleteHighlight')}
          </button>
        </div>
      </div>
    </aside>
  );
}

interface ListProps {
  annotations: readonly WebAnnotation[];
  onChoose: (annotation: WebAnnotation) => void;
  onClose: () => void;
}

function chapterOf(annotation: WebAnnotation): number {
  return cfiSpine(annotation.cfi) ?? 0;
}

export function AnnotationList({ annotations, onChoose, onClose }: ListProps): ReactNode {
  const { t } = useTranslation();
  const panel = useRef<HTMLElement>(null);
  const focusFirst = useCallback(() => {
    panel.current?.querySelector<HTMLElement>('button')?.focus();
  }, []);
  useReturnFocus();
  useEscape(onClose, focusFirst);
  const ordered = [...annotations].sort(
    (a, b) => chapterOf(a) - chapterOf(b) || a.created.localeCompare(b.created),
  );
  return (
    <nav ref={panel} className={styles.toc} aria-label={t('library.reader.annotations')}>
      <PanelHeader
        title={t('library.reader.annotations')}
        closeLabel={t('library.reader.closeAnnotations')}
        onClose={onClose}
      />
      {ordered.length === 0 ? (
        <p className={css.empty}>{t('library.reader.noAnnotations')}</p>
      ) : (
        <ol className={styles.tocList}>
          {ordered.map((annotation) => (
            <li key={annotation.id}>
              <button
                type="button"
                className={cx(
                  styles.tocItem,
                  css.item,
                  annotation.kind === 'bookmark' ? css.bookmark : SWATCHES[annotation.colour],
                )}
                onClick={() => {
                  onChoose(annotation);
                }}
              >
                {annotation.kind === 'bookmark' ? (
                  <span className={css.kind}>
                    <Icon name="bookmark" size={14} />
                    {t('library.reader.bookmark')}
                  </span>
                ) : null}
                <span className={css.excerpt}>{annotation.text}</span>
                {annotation.note === '' ? null : (
                  <span className={css.itemNote}>{annotation.note}</span>
                )}
                <span className={css.chapter}>
                  {t('library.reader.annotationChapter', { chapter: chapterOf(annotation) + 1 })}
                </span>
              </button>
            </li>
          ))}
        </ol>
      )}
    </nav>
  );
}

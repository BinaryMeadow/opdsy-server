import type { MouseEvent, ReactNode, RefObject } from 'react';
import { useCallback, useLayoutEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { cx } from '../../components/format';
import { Icon } from '../../components/Icon';
import type { DefinitionRequest, InstalledDictionary } from './dictionary';
import { useDefinition, useInstalledDictionary } from './dictionary';
import styles from './reader.module.css';
import tools from './tools.module.css';
import { useEscape, useReturnFocus } from './useEscape';
import type { Anchored } from './useReaderSelection';
import { useReaderSelection } from './useReaderSelection';

interface SelectionBarProps {
  at: Anchored;
  onHighlight: () => void;
  onDefine: (() => void) | null;
}

function SelectionBar({ at, onHighlight, onDefine }: SelectionBarProps): ReactNode {
  const { t } = useTranslation();
  const ref = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    ref.current?.style.setProperty('--define-x', `${String(at.x)}px`);
    ref.current?.style.setProperty('--define-y', `${String(at.y)}px`);
  }, [at.x, at.y]);
  const keep = (event: MouseEvent): void => {
    event.preventDefault();
  };
  const label = at.word === null ? '' : (at.word.phrase ?? at.word.word);
  return (
    <div
      ref={ref}
      role="toolbar"
      aria-label={t('library.reader.selection')}
      className={cx(tools.selectionBar, at.above && tools.defineAbove)}
    >
      <button
        type="button"
        className={tools.selectionAction}
        onMouseDown={keep}
        onClick={onHighlight}
      >
        <Icon name="highlighter" size={16} />
        {t('library.reader.highlight')}
      </button>
      {onDefine === null ? null : (
        <button
          type="button"
          className={tools.selectionAction}
          aria-label={t('library.reader.defineWord', { word: label })}
          onMouseDown={keep}
          onClick={onDefine}
        >
          <Icon name="dictionary" size={16} />
          {t('library.reader.define')}
        </button>
      )}
    </div>
  );
}

function Senses({ request }: { request: DefinitionRequest }): ReactNode {
  const { t } = useTranslation();
  const definition = useDefinition(request);
  const label = request.phrase ?? request.word;
  if (definition.isPending) {
    return (
      <p className={tools.definitionNote}>
        {t('library.reader.definitionLoading', { word: label })}
      </p>
    );
  }
  if (definition.isError) {
    return (
      <p className={tools.definitionNote} role="status">
        {definition.error instanceof ApiError && definition.error.status === 404
          ? t('library.reader.definitionMissing', { word: label })
          : definition.error.message}
      </p>
    );
  }
  const data = definition.data;
  return (
    <div className={tools.definitionBody} data-testid="definition">
      <p className={tools.definitionWord}>
        <strong>{data.word}</strong>
        {data.pronunciation === null ? null : <span> {data.pronunciation}</span>}
      </p>
      {data.queried === null ? null : (
        <p className={tools.definitionNote}>
          {t('library.reader.definitionQueried', { word: data.word, queried: data.queried })}
        </p>
      )}
      <ol className={tools.senses}>
        {data.senses.map((sense, index) => (
          <li key={String(index)}>
            <em className={tools.partOfSpeech}>{sense.partOfSpeech}</em> {sense.gloss}
            {sense.example === null ? null : (
              <span className={tools.definitionNote}>
                {t('library.reader.definitionExample', { example: sense.example })}
              </span>
            )}
            {sense.synonyms === null || sense.synonyms.length === 0 ? null : (
              <span className={tools.definitionNote}>
                {t('library.reader.definitionSynonyms', { words: sense.synonyms.join(', ') })}
              </span>
            )}
          </li>
        ))}
      </ol>
    </div>
  );
}

interface PanelProps {
  request: DefinitionRequest;
  dictionary: InstalledDictionary;
  frame: RefObject<HTMLIFrameElement | null>;
  onClose: () => void;
}

function DefinitionPanel({ request, dictionary, frame, onClose }: PanelProps): ReactNode {
  const { t } = useTranslation();
  const close = useRef<HTMLButtonElement>(null);
  const focusClose = useCallback(() => {
    close.current?.focus();
  }, []);
  useReturnFocus(frame);
  useEscape(onClose, focusClose);
  return (
    <aside
      className={cx(styles.toc, tools.definitionPanel)}
      aria-label={t('library.reader.definition')}
    >
      <div className={styles.tocHeader}>
        <h2>{t('library.reader.definition')}</h2>
        <button
          ref={close}
          type="button"
          className={styles.tool}
          aria-label={t('library.reader.closeDefinition')}
          onClick={onClose}
        >
          <Icon name="close" size={18} />
        </button>
      </div>
      <Senses request={request} />
      <p className={tools.definitionSource}>
        {t('library.reader.definitionSource', {
          source: dictionary.source,
          licence: dictionary.licence,
        })}
      </p>
    </aside>
  );
}

interface DefineLayerProps {
  frame: RefObject<HTMLIFrameElement | null>;
  loads: number;
  onHighlight: (selected: Anchored) => void;
}

export function DefineLayer({ frame, loads, onHighlight }: DefineLayerProps): ReactNode {
  const dictionary = useInstalledDictionary();
  const installed = dictionary.data ?? null;
  const [selected, clear] = useReaderSelection(frame, loads);
  const [request, setRequest] = useState<DefinitionRequest | null>(null);
  const closePanel = useCallback(() => {
    setRequest(null);
  }, []);
  const word = selected?.word ?? null;
  return (
    <>
      {selected === null ? null : (
        <SelectionBar
          at={selected}
          onHighlight={() => {
            onHighlight(selected);
            clear();
          }}
          onDefine={
            installed === null || word === null
              ? null
              : () => {
                  setRequest({ word: word.word, phrase: word.phrase });
                  clear();
                }
          }
        />
      )}
      {request === null || installed === null ? null : (
        <DefinitionPanel
          request={request}
          dictionary={installed}
          frame={frame}
          onClose={closePanel}
        />
      )}
    </>
  );
}

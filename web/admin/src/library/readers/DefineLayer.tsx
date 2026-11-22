import type { ReactNode, RefObject } from 'react';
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
import type { Anchored } from './useSelectionDefine';
import { useSelectionDefine } from './useSelectionDefine';

function DefineButton({ at, onDefine }: { at: Anchored; onDefine: () => void }): ReactNode {
  const { t } = useTranslation();
  const ref = useRef<HTMLButtonElement>(null);
  useLayoutEffect(() => {
    ref.current?.style.setProperty('--define-x', `${String(at.x)}px`);
    ref.current?.style.setProperty('--define-y', `${String(at.y)}px`);
  }, [at.x, at.y]);
  const label = at.phrase ?? at.word;
  return (
    <button
      ref={ref}
      type="button"
      className={cx(tools.defineButton, at.above && tools.defineAbove)}
      aria-label={t('library.reader.defineWord', { word: label })}
      onMouseDown={(event) => {
        event.preventDefault();
      }}
      onClick={onDefine}
    >
      <Icon name="dictionary" size={16} />
      {t('library.reader.define')}
    </button>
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

export function DefineLayer({
  frame,
  loads,
}: {
  frame: RefObject<HTMLIFrameElement | null>;
  loads: number;
}): ReactNode {
  const dictionary = useInstalledDictionary();
  const installed = dictionary.data ?? null;
  const [selected, clear] = useSelectionDefine(frame, loads, installed !== null);
  const [request, setRequest] = useState<DefinitionRequest | null>(null);
  const closePanel = useCallback(() => {
    setRequest(null);
  }, []);
  if (installed === null) {
    return null;
  }
  return (
    <>
      {selected === null ? null : (
        <DefineButton
          at={selected}
          onDefine={() => {
            setRequest({ word: selected.word, phrase: selected.phrase });
            clear();
          }}
        />
      )}
      {request === null ? null : (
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

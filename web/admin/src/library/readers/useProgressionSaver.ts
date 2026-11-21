import { useQueryClient } from '@tanstack/react-query';
import { useCallback, useEffect, useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { antiforgeryHeader } from '../../api/client';
import { publicationPath } from '../api';
import type { Position } from '../progression';
import { deviceId, toDocument } from '../progression';

const DELAY = 1200;
const KEEP = new Set(['pages', 'audiobook', 'epub']);

export function useProgressionSaver(publicationId: number): (position: Position) => void {
  const { t } = useTranslation();
  const client = useQueryClient();
  const pending = useRef<Position | null>(null);
  const timer = useRef<number | undefined>(undefined);
  const headers = useRef<Record<string, string> | null>(null);
  const deviceName = t('library.reader.deviceName');

  const flush = useCallback((): Promise<unknown> => {
    window.clearTimeout(timer.current);
    const position = pending.current;
    pending.current = null;
    if (position === null) {
      return Promise.resolve();
    }
    const body = JSON.stringify(toDocument(position, { id: deviceId(), name: deviceName }));
    const send = (token: Record<string, string>): Promise<unknown> =>
      fetch(publicationPath(publicationId, '/progression'), {
        method: 'PUT',
        credentials: 'same-origin',
        keepalive: true,
        headers: { ...token, 'Content-Type': 'application/opds-progression+json' },
        body,
      });
    const sent = headers.current === null ? antiforgeryHeader().then(send) : send(headers.current);
    return sent.catch(() => undefined);
  }, [publicationId, deviceName]);

  useEffect(() => {
    void antiforgeryHeader()
      .then((value) => {
        headers.current = value;
      })
      .catch(() => undefined);
    const hidden = (): void => {
      if (document.visibilityState === 'hidden') {
        void flush();
      }
    };
    const leave = (): void => {
      void flush();
    };
    document.addEventListener('visibilitychange', hidden);
    window.addEventListener('pagehide', leave);
    return () => {
      document.removeEventListener('visibilitychange', hidden);
      window.removeEventListener('pagehide', leave);
      void flush().then(() =>
        client.invalidateQueries({
          queryKey: ['library'],
          predicate: (query) => !KEEP.has(String(query.queryKey[1])),
        }),
      );
    };
  }, [flush, client]);

  return useCallback(
    (position: Position) => {
      pending.current = position;
      window.clearTimeout(timer.current);
      timer.current = window.setTimeout(() => {
        void flush();
      }, DELAY);
    },
    [flush],
  );
}

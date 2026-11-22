import type { Dispatch, RefObject, SetStateAction } from 'react';
import { useCallback, useId, useRef, useState } from 'react';
import { useDismiss } from './useDismiss';

interface Disclosure<T extends HTMLElement> {
  open: boolean;
  setOpen: Dispatch<SetStateAction<boolean>>;
  root: RefObject<T | null>;
  trigger: RefObject<HTMLButtonElement | null>;
  id: string;
  close: (refocus: boolean) => void;
}

export function useDisclosure<T extends HTMLElement>(): Disclosure<T> {
  const [open, setOpen] = useState(false);
  const root = useRef<T>(null);
  const trigger = useRef<HTMLButtonElement>(null);
  const id = useId();
  const close = useCallback((refocus: boolean) => {
    setOpen(false);
    if (refocus) {
      trigger.current?.focus();
    }
  }, []);
  useDismiss(open, close, root);
  return { open, setOpen, root, trigger, id, close };
}

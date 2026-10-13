import { useEffect, useState } from 'react';

export function useDebounced<T>(value: T, delay = 400): T {
  const [current, setCurrent] = useState(value);
  useEffect(() => {
    const handle = window.setTimeout(() => {
      setCurrent(value);
    }, delay);
    return () => {
      window.clearTimeout(handle);
    };
  }, [value, delay]);
  return current;
}

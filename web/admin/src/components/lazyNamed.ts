import type { ComponentType, FC } from 'react';
import { lazy } from 'react';

export function lazyNamed<P>(load: () => Promise<ComponentType<P>>): FC<P> {
  return lazy<P>(async () => ({ default: await load() }));
}

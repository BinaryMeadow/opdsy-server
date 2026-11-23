import { describe, expect, it } from 'vitest';
import { moved } from './ProviderPriority';

describe('moved', () => {
  it('moves a provider up or down one place', () => {
    expect(moved(['a', 'b', 'c'], 2, 1)).toEqual(['a', 'c', 'b']);
    expect(moved(['a', 'b', 'c'], 0, 1)).toEqual(['b', 'a', 'c']);
  });
});

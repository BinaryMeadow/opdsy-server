import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, describe, expect, it } from 'vitest';
import { SourceLink } from './SourceLink';

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

const host = document.createElement('div');
document.body.append(host);
const root = createRoot(host);

afterEach(() => {
  void act(() => {
    root.render(null);
  });
});

function render(url: string | null): HTMLAnchorElement | null {
  void act(() => {
    root.render(<SourceLink url={url} provider="Open Library" />);
  });
  return host.querySelector('a');
}

describe('SourceLink', () => {
  it('links to the provider page without sending a referrer', () => {
    const link = render('https://openlibrary.org/books/OL7353617M');
    expect(link?.href).toBe('https://openlibrary.org/books/OL7353617M');
    expect(link?.rel).toBe('noopener noreferrer');
  });

  it('renders nothing for missing or unsafe links', () => {
    expect(render(null)).toBeNull();
    expect(render('javascript:alert(1)')).toBeNull();
    expect(render('not a url')).toBeNull();
  });
});

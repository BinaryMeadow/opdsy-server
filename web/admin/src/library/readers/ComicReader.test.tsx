import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { MemoryRouter } from 'react-router';
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';
import { initialiseI18n } from '../../i18n';
import { ComicReader } from './ComicReader';

vi.mock('./useProgressionSaver', () => ({ useProgressionSaver: () => () => undefined }));
vi.mock('../annotations/usePageBookmarks', () => ({
  usePageBookmarks: () => ({
    annotations: [],
    bookmarked: false,
    listOpen: false,
    setListOpen: () => undefined,
    toggle: () => undefined,
  }),
}));

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

const host = document.createElement('div');
document.body.append(host);
const root = createRoot(host);

beforeAll(() => initialiseI18n('en-GB'));

beforeEach(() => {
  Element.prototype.scrollTo = () => undefined;
  Element.prototype.scrollIntoView = () => undefined;
  window.matchMedia = () => ({ matches: false }) as MediaQueryList;
});

afterEach(() => {
  void act(() => {
    root.render(null);
  });
});

function render(): void {
  void act(() => {
    root.render(
      <MemoryRouter>
        <ComicReader
          publicationId={7}
          identifier="urn:test"
          title="Test comic"
          manifest={{
            fileId: 1,
            mediaType: 'application/vnd.comicbook+zip',
            readingProgression: 'ltr',
            pages: [0, 1, 2].map((index) => ({
              index,
              mediaType: 'image/jpeg',
              width: null,
              height: null,
            })),
          }}
          initial={null}
        />
      </MemoryRouter>,
    );
  });
}

function query(selector: string): HTMLElement {
  const element = host.querySelector<HTMLElement>(selector);
  if (element === null) {
    throw new Error(`Missing ${selector}`);
  }
  return element;
}

function click(element: Element): void {
  void act(() => {
    element.dispatchEvent(new MouseEvent('click', { bubbles: true, button: 0 }));
  });
}

function hidden(): boolean {
  return query('header').hasAttribute('inert');
}

function pageLabel(): string {
  return query('label').textContent;
}

describe('ComicReader clean view', () => {
  it('toggles the controls when the centre of the page is clicked', () => {
    render();
    expect(hidden()).toBe(false);
    click(query('img'));
    expect(hidden()).toBe(true);
    expect(query('label').closest('[inert]')).not.toBeNull();
    click(query('img'));
    expect(hidden()).toBe(false);
  });

  it('keeps side zones turning pages without toggling the controls', () => {
    render();
    click(query('button[tabindex="-1"][aria-label="Next page"]'));
    expect(pageLabel()).toBe('2 / 3');
    expect(hidden()).toBe(false);
    click(query('button[tabindex="-1"][aria-label="Previous page"]'));
    expect(pageLabel()).toBe('1 / 3');
    expect(hidden()).toBe(false);
  });

  it('hides the controls from the toolbar and restores them with Escape', () => {
    render();
    click(query('button[aria-label^="Hide controls"]'));
    expect(hidden()).toBe(true);
    void act(() => {
      window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    });
    expect(hidden()).toBe(false);
  });
});

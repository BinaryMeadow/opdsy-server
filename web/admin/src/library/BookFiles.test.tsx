import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initialiseI18n } from '../i18n';
import { BookFiles } from './BookFiles';
import type { WebPublicationDetail } from './types';

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

const host = document.createElement('div');
document.body.append(host);
const root = createRoot(host);

beforeAll(async () => {
  await initialiseI18n('en-GB');
  HTMLDialogElement.prototype.showModal = vi.fn(function (this: HTMLDialogElement) {
    this.setAttribute('open', '');
  });
  HTMLDialogElement.prototype.close = vi.fn(function (this: HTMLDialogElement) {
    this.removeAttribute('open');
    this.dispatchEvent(new Event('close'));
  });
  window.matchMedia = vi.fn(() => ({ matches: true }) as MediaQueryList);
});

afterEach(() => {
  void act(() => {
    root.render(null);
  });
});

function book(count: number, audiobookPackage: boolean): WebPublicationDetail {
  const files = Array.from({ length: count }, (_, index) => ({
    id: index + 1,
    mediaType: 'audio/mpeg',
    fileName: `${String(index + 1).padStart(2, '0')} Chapter.mp3`,
    length: 1024,
    libraryId: 1,
    libraryName: 'Books',
    duration: 60,
    trackTitle: `Chapter ${String(index + 1)}`,
    relativePath: `Voyage/${String(index + 1).padStart(2, '0')} Chapter.mp3`,
  }));
  return {
    card: { id: 4, title: 'The Long Voyage' },
    files,
    audiobookPackage,
  } as unknown as WebPublicationDetail;
}

function render(detail: WebPublicationDetail): void {
  void act(() => {
    root.render(<BookFiles detail={detail} />);
  });
}

function downloadAll(): HTMLAnchorElement | null {
  return host.querySelector('a[href="/api/library/publications/4/audiobook/package"]');
}

function showAll(): HTMLButtonElement {
  const button = [...host.querySelectorAll('button')].find((item) =>
    item.textContent.includes('Show all'),
  );
  if (!button) {
    throw new Error('Show all button not found');
  }
  return button;
}

describe('BookFiles', () => {
  it('lists a few files inline without a drawer', () => {
    render(book(4, false));

    expect(host.querySelectorAll('li')).toHaveLength(4);
    expect(host.querySelector('dialog')).toBeNull();
    expect(downloadAll()).toBeNull();
  });

  it('summarises long audiobooks and offers the package download', () => {
    render(book(80, true));

    expect(host.querySelectorAll('ol li')).toHaveLength(3);
    expect(showAll().textContent).toContain('Show all 80 files');
    expect(downloadAll()?.getAttribute('aria-label')).toBe(
      'Download all 80 files as one audiobook package',
    );
  });

  it('filters the full list in the drawer and returns focus on close', () => {
    render(book(80, true));
    const opener = showAll();

    void act(() => {
      opener.click();
    });
    const dialog = host.querySelector('dialog');
    expect(dialog?.hasAttribute('open')).toBe(true);
    expect(dialog?.querySelectorAll('li')).toHaveLength(80);

    const input = dialog?.querySelector('input');
    if (!input) {
      throw new Error('Filter not found');
    }
    expect(document.activeElement).toBe(input);
    void act(() => {
      const descriptor = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value');
      descriptor?.set?.call(input, 'chapter 7');
      input.dispatchEvent(new Event('input', { bubbles: true }));
    });
    expect(dialog?.textContent).toContain('11 of 80 files');

    void act(() => {
      dialog?.close();
    });
    expect(dialog?.querySelector('li')).toBeNull();
    expect(document.activeElement).toBe(opener);
  });
});

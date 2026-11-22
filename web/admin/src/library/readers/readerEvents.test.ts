import { describe, expect, it } from 'vitest';
import { isEditableTarget, linkAction } from './readerEvents';

const BASE = 'https://books.example/api/web/publications/1/epub/OEBPS/ch1.xhtml';
const ORIGIN = 'https://books.example';

describe('reader link handling', () => {
  it('lets links within the book navigate in the frame', () => {
    expect(linkAction('ch2.xhtml#note', BASE, ORIGIN)).toEqual({ kind: 'follow' });
  });

  it.each(['https://example.org/page', 'http://example.org/', 'mailto:reader@example.org'])(
    'opens %s in a new window',
    (href) => {
      expect(linkAction(href, BASE, ORIGIN)).toEqual({ kind: 'open', href: new URL(href).href });
    },
  );

  it.each([
    'javascript:alert(1)',
    'data:text/html,<script>alert(1)</script>',
    'file:///etc/passwd',
    'ms-settings:privacy',
    'vbscript:msgbox(1)',
  ])('blocks %s', (href) => {
    expect(linkAction(href, BASE, ORIGIN)).toEqual({ kind: 'block' });
  });
});

describe('editable targets', () => {
  it.each([
    '<select><option>a</option></select>',
    '<textarea></textarea>',
    '<input type="range" />',
    '<div contenteditable="true"><span>text</span></div>',
  ])('treats %s as editable', (markup) => {
    const host = document.createElement('div');
    host.innerHTML = markup;
    const target = host.querySelector('span') ?? host.firstElementChild;
    expect(isEditableTarget(target)).toBe(true);
  });

  it('does not treat buttons or the window as editable', () => {
    expect(isEditableTarget(document.createElement('button'))).toBe(false);
    expect(isEditableTarget(window)).toBe(false);
    expect(isEditableTarget(null)).toBe(false);
  });
});

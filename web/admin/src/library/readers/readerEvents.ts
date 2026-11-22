const EDITABLE =
  'input, select, textarea, [contenteditable=""], [contenteditable="true"], [contenteditable="plaintext-only"]';

const SAFE_PROTOCOLS = new Set(['http:', 'https:', 'mailto:']);

export type LinkAction = { kind: 'follow' } | { kind: 'block' } | { kind: 'open'; href: string };

export function isEditableTarget(target: EventTarget | null): boolean {
  const element = target as Partial<Element> | null;
  return typeof element?.closest === 'function' && element.closest(EDITABLE) !== null;
}

export function isNavigationKeyIgnored(event: KeyboardEvent): boolean {
  return event.altKey || event.ctrlKey || event.metaKey || isEditableTarget(event.target);
}

export function linkAction(href: string, base: string, origin: string): LinkAction {
  let url: URL;
  try {
    url = new URL(href, base);
  } catch {
    return { kind: 'block' };
  }
  if (!SAFE_PROTOCOLS.has(url.protocol)) {
    return { kind: 'block' };
  }
  return url.origin === origin ? { kind: 'follow' } : { kind: 'open', href: url.href };
}

export function isElement(target: EventTarget | null): target is Element {
  return target !== null && 'closest' in target && 'getAttribute' in target;
}

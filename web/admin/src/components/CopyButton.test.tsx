import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initialiseI18n } from '../i18n';
import { CopyButton } from './CopyButton';

(globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;

const host = document.createElement('div');
document.body.append(host);
const root = createRoot(host);

beforeAll(() => initialiseI18n('en-GB'));

afterEach(() => {
  void act(() => {
    root.render(null);
  });
  vi.restoreAllMocks();
  Reflect.deleteProperty(document, 'execCommand');
});

async function clickCopy(): Promise<string> {
  void act(() => {
    root.render(<CopyButton value="secret-value" label="Copy password" />);
  });
  const button = host.querySelector('button');
  if (button === null) {
    throw new Error('CopyButton did not render');
  }
  await act(async () => {
    button.click();
    await Promise.resolve();
  });
  return host.querySelector('[role="status"]')?.textContent ?? '';
}

describe('CopyButton', () => {
  it('copies through a selected text field when the clipboard API is unavailable over plain HTTP', async () => {
    expect(window.isSecureContext).not.toBe(true);
    let copied = '';
    const execCommand = vi.fn((command: string) => {
      const field = document.activeElement;
      copied = field instanceof HTMLTextAreaElement ? field.value : '';
      return command === 'copy';
    });
    Object.defineProperty(document, 'execCommand', { configurable: true, value: execCommand });

    const status = await clickCopy();

    expect(execCommand).toHaveBeenCalledWith('copy');
    expect(copied).toBe('secret-value');
    expect(status).toBe('Copied to the clipboard');
    expect(document.querySelector('textarea')).toBeNull();
  });

  it('reports a failure when no copy method works', async () => {
    Object.defineProperty(document, 'execCommand', {
      configurable: true,
      value: vi.fn(() => false),
    });

    const status = await clickCopy();

    expect(status).not.toBe('');
    expect(status).not.toBe('Copied to the clipboard');
  });
});

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createSpeaker } from './speaker';
import { fetchSpeech } from './speech';

vi.mock('./speech', () => ({ fetchSpeech: vi.fn() }));

class FakeAudio {
  static last: FakeAudio | null = null;
  playbackRate = 1;
  duration = Number.NaN;
  currentTime = 0;
  paused = true;
  onended: (() => void) | null = null;
  onerror: (() => void) | null = null;
  onplaying: (() => void) | null = null;

  constructor() {
    FakeAudio.last = this;
  }

  play(): Promise<void> {
    this.paused = false;
    return Promise.resolve();
  }

  pause(): void {
    this.paused = true;
  }
}

const flush = (): Promise<void> => new Promise((resolve) => setTimeout(resolve, 0));

describe('createSpeaker with a natural voice', () => {
  beforeEach(() => {
    vi.stubGlobal('Audio', FakeAudio);
    vi.stubGlobal('URL', { ...URL, createObjectURL: () => 'blob:x', revokeObjectURL: vi.fn() });
    document.body.innerHTML = Array.from(
      { length: 6 },
      (_, index) => `<p>${`Paragraph ${String(index)} has a sentence in it. `.repeat(12)}</p>`,
    ).join('');
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    vi.mocked(fetchSpeech).mockReset();
    FakeAudio.last = null;
  });

  it('keeps the prefetched next chunk when moving on instead of fetching it again', async () => {
    const signals = new Map<string, AbortSignal>();
    vi.mocked(fetchSpeech).mockImplementation((text, _voice, signal) => {
      signals.set(text, signal);
      return Promise.resolve(new Blob([new Uint8Array(1000)]));
    });
    const speaker = createSpeaker({
      frame: () => ({ contentDocument: document, contentWindow: null }) as HTMLIFrameElement,
      settings: () => ({ rate: 1, voice: null, natural: 'en/voice' }),
      onFinished: vi.fn(),
      onFailed: vi.fn(),
    });

    expect(speaker.start(false)).toBe(true);
    await flush();
    const [first, second] = vi.mocked(fetchSpeech).mock.calls.map(([text]) => text);
    expect(second).toBeDefined();

    FakeAudio.last?.onended?.();
    await flush();

    const texts = vi.mocked(fetchSpeech).mock.calls.map(([text]) => text);
    expect(texts.filter((text) => text === second)).toHaveLength(1);
    expect(signals.get(second ?? '')?.aborted).toBe(false);
    expect(texts.slice(0, 2)).toEqual([first, second]);
    expect(texts).toHaveLength(3);
  });
});

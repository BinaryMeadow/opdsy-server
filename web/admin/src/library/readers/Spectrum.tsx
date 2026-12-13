import type { ReactNode, RefObject } from 'react';
import { useEffect, useRef } from 'react';
import styles from './audio.module.css';

const BARS = 40;
const SEGMENTS = 16;
const LOWEST = 40;
const HIGHEST = 12000;
const PEAK_HOLD = 24;
const PEAK_FALL = 0.015;
const GAP = 3;
const GHOST = 0.08;
const BASELINE = 0.25;

interface Graph {
  context: AudioContext;
  source: MediaElementAudioSourceNode;
  analyser: AnalyserNode;
}

interface Palette {
  low: string;
  mid: string;
  high: string;
  peak: string;
}

interface Meter {
  levels: Float32Array;
  peaks: Float32Array;
  holds: Uint8Array;
}

const graphs = new WeakMap<HTMLMediaElement, Graph>();
const pending = new WeakSet<HTMLMediaElement>();

function connect(element: HTMLMediaElement): void {
  const existing = graphs.get(element);
  if (existing !== undefined) {
    void existing.context.resume();
    return;
  }
  if (pending.has(element) || typeof window.AudioContext !== 'function') {
    return;
  }
  pending.add(element);
  const context = new window.AudioContext();
  void context
    .resume()
    .then(() => {
      if (context.state !== 'running' || !pending.has(element)) {
        pending.delete(element);
        void context.close();
        return;
      }
      const analyser = context.createAnalyser();
      analyser.fftSize = 4096;
      analyser.smoothingTimeConstant = 0.7;
      analyser.minDecibels = -85;
      analyser.maxDecibels = -30;
      const source = context.createMediaElementSource(element);
      source.connect(analyser);
      analyser.connect(context.destination);
      graphs.set(element, { context, source, analyser });
    })
    .catch(() => {
      pending.delete(element);
    });
}

function release(element: HTMLMediaElement): void {
  pending.delete(element);
  const graph = graphs.get(element);
  if (graph === undefined) {
    return;
  }
  graphs.delete(element);
  graph.source.disconnect();
  graph.analyser.disconnect();
  void graph.context.close().catch(() => undefined);
}

function readPalette(element: HTMLElement): Palette {
  const style = getComputedStyle(element);
  const read = (name: string, fallback: string): string => {
    const value = style.getPropertyValue(name).trim();
    return value === '' ? fallback : value;
  };
  return {
    low: read('--color-accent', '#7c5cff'),
    mid: read('--color-warning', '#ffb454'),
    high: read('--color-danger', '#ff5c7c'),
    peak: read('--color-text', '#f5f5fa'),
  };
}

function bandEdges(sampleRate: number, binCount: number): number[] {
  const binWidth = sampleRate / 2 / binCount;
  const edges: number[] = [];
  for (let index = 0; index <= BARS; index += 1) {
    const frequency = LOWEST * (HIGHEST / LOWEST) ** (index / BARS);
    edges.push(Math.min(binCount - 1, Math.round(frequency / binWidth)));
  }
  return edges;
}

function measure(
  graph: Graph | undefined,
  data: Uint8Array<ArrayBuffer>,
  target: Float32Array,
): void {
  if (graph === undefined) {
    target.fill(0);
    return;
  }
  graph.analyser.getByteFrequencyData(data);
  const edges = bandEdges(graph.context.sampleRate, graph.analyser.frequencyBinCount);
  for (let bar = 0; bar < BARS; bar += 1) {
    const from = edges[bar] ?? 0;
    const to = Math.max(from + 1, edges[bar + 1] ?? from + 1);
    let loudest = 0;
    for (let bin = from; bin < to; bin += 1) {
      loudest = Math.max(loudest, data[bin] ?? 0);
    }
    const tilt = 0.8 + (0.45 * bar) / BARS;
    target[bar] = Math.min(1, (loudest / 255) * tilt);
  }
}

function settle(meter: Meter, target: Float32Array): boolean {
  let moving = false;
  for (let bar = 0; bar < BARS; bar += 1) {
    const goal = target[bar] ?? 0;
    const level = Math.max(goal, (meter.levels[bar] ?? 0) - 0.04);
    meter.levels[bar] = level;
    const peak = meter.peaks[bar] ?? 0;
    if (level >= peak) {
      meter.peaks[bar] = level;
      meter.holds[bar] = PEAK_HOLD;
    } else if ((meter.holds[bar] ?? 0) > 0) {
      meter.holds[bar] = (meter.holds[bar] ?? 1) - 1;
    } else {
      meter.peaks[bar] = Math.max(0, peak - PEAK_FALL);
    }
    moving ||= level > 0 || (meter.peaks[bar] ?? 0) > 0;
  }
  return moving;
}

function segmentColour(segment: number, palette: Palette): string {
  const ratio = segment / SEGMENTS;
  if (ratio >= 0.85) {
    return palette.high;
  }
  return ratio >= 0.6 ? palette.mid : palette.low;
}

// While paused only a faint baseline is drawn, so the idle meter does not read as a grid of noise.
function unlitAlpha(segment: number, playing: boolean): number {
  if (segment === 0) {
    return BASELINE;
  }
  return playing ? GHOST : 0;
}

function draw(canvas: HTMLCanvasElement, meter: Meter, palette: Palette, playing: boolean): void {
  const context = canvas.getContext('2d');
  if (context === null) {
    return;
  }
  const scale = window.devicePixelRatio || 1;
  const gap = GAP * scale;
  const width = canvas.width;
  const height = canvas.height;
  const barWidth = (width - gap * (BARS - 1)) / BARS;
  const segmentHeight = (height - gap * (SEGMENTS - 1)) / SEGMENTS;
  context.clearRect(0, 0, width, height);
  for (let bar = 0; bar < BARS; bar += 1) {
    const x = bar * (barWidth + gap);
    const lit = Math.round((meter.levels[bar] ?? 0) * SEGMENTS);
    const peak = Math.min(SEGMENTS - 1, Math.round((meter.peaks[bar] ?? 0) * SEGMENTS) - 1);
    for (let segment = 0; segment < SEGMENTS; segment += 1) {
      const y = height - (segment + 1) * segmentHeight - segment * gap;
      const isPeak = segment === peak && peak >= lit;
      context.globalAlpha = segment < lit || isPeak ? 1 : unlitAlpha(segment, playing);
      context.fillStyle = isPeak ? palette.peak : segmentColour(segment, palette);
      context.fillRect(x, y, barWidth, segmentHeight);
    }
  }
  context.globalAlpha = 1;
}

function fit(canvas: HTMLCanvasElement): void {
  const scale = window.devicePixelRatio || 1;
  canvas.width = Math.max(1, Math.round(canvas.clientWidth * scale));
  canvas.height = Math.max(1, Math.round(canvas.clientHeight * scale));
}

function useConnectOnGesture(audioRef: RefObject<HTMLAudioElement | null>): void {
  useEffect(() => {
    const prime = (): void => {
      if (audioRef.current !== null) {
        connect(audioRef.current);
      }
    };
    const element = audioRef.current;
    window.addEventListener('pointerdown', prime, true);
    window.addEventListener('keydown', prime, true);
    element?.addEventListener('play', prime);
    return () => {
      window.removeEventListener('pointerdown', prime, true);
      window.removeEventListener('keydown', prime, true);
      element?.removeEventListener('play', prime);
      if (element !== null && !element.isConnected) {
        release(element);
      }
    };
  }, [audioRef]);
}

export function Spectrum({
  audioRef,
  playing,
}: {
  audioRef: RefObject<HTMLAudioElement | null>;
  playing: boolean;
}): ReactNode {
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const meterRef = useRef<Meter>({
    levels: new Float32Array(BARS),
    peaks: new Float32Array(BARS),
    holds: new Uint8Array(BARS),
  });
  useConnectOnGesture(audioRef);

  useEffect(() => {
    const canvas = canvasRef.current;
    if (canvas === null) {
      return undefined;
    }
    const palette = readPalette(canvas);
    const meter = meterRef.current;
    const still = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    const data = new Uint8Array(2048);
    const target = new Float32Array(BARS);
    let frame = 0;
    const tick = (): void => {
      const element = audioRef.current;
      const graph = playing && element !== null ? graphs.get(element) : undefined;
      measure(graph, data, target);
      const moving = settle(meter, target);
      draw(canvas, meter, palette, playing);
      frame = playing || moving ? requestAnimationFrame(tick) : 0;
    };
    const observer = new ResizeObserver(() => {
      fit(canvas);
      draw(canvas, meter, palette, playing);
    });
    observer.observe(canvas);
    if (!still) {
      frame = requestAnimationFrame(tick);
    }
    return () => {
      cancelAnimationFrame(frame);
      observer.disconnect();
    };
  }, [audioRef, playing]);

  return <canvas ref={canvasRef} className={styles.spectrum} aria-hidden="true" />;
}

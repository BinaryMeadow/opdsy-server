import { describe, expect, it } from 'vitest';
import {
  alignmentPositions,
  blockLayout,
  dataModuleOrder,
  encodeQr,
  functionPatterns,
  gfMultiply,
  maskApplies,
  rawDataModules,
  versionBits,
} from './encoder';
import type { QrMatrix } from './encoder';

function readFormat(matrix: QrMatrix): { level: number; mask: number } {
  const module = (x: number, y: number): number => (matrix.modules[y]![x]! ? 1 : 0);
  let bits = 0;
  const positions: [number, number][] = [
    [8, 0],
    [8, 1],
    [8, 2],
    [8, 3],
    [8, 4],
    [8, 5],
    [8, 7],
    [8, 8],
    [7, 8],
    [5, 8],
    [4, 8],
    [3, 8],
    [2, 8],
    [1, 8],
    [0, 8],
  ];
  positions.forEach(([x, y], index) => {
    bits |= module(x, y) << index;
  });
  let second = 0;
  for (let i = 0; i < 8; i++) {
    second |= module(matrix.size - 1 - i, 8) << i;
  }
  for (let i = 8; i < 15; i++) {
    second |= module(8, matrix.size - 15 + i) << i;
  }
  expect(second).toBe(bits);
  const unmasked = bits ^ 0x5412;
  let remainder = unmasked >>> 10;
  for (let i = 0; i < 10; i++) {
    remainder = (remainder << 1) ^ ((remainder >>> 9) * 0x537);
  }
  expect(remainder & 0x3ff).toBe(unmasked & 0x3ff);
  return { level: unmasked >>> 13, mask: (unmasked >>> 10) & 7 };
}

function readCodewords(matrix: QrMatrix, mask: number): number[] {
  const order = dataModuleOrder(functionPatterns(matrix.version));
  const codewords: number[] = [];
  order.forEach(([x, y], index) => {
    const raw = matrix.modules[y]![x]! !== maskApplies(mask, x, y);
    if (index >>> 3 >= codewords.length) {
      codewords.push(0);
    }
    codewords[index >>> 3] = (codewords[index >>> 3]! << 1) | (raw ? 1 : 0);
  });
  return codewords.slice(0, Math.floor(rawDataModules(matrix.version) / 8));
}

function power(exponent: number): number {
  let value = 1;
  for (let i = 0; i < exponent; i++) {
    value = gfMultiply(value, 2);
  }
  return value;
}

function syndromesAreZero(block: readonly number[], ecc: number): boolean {
  for (let i = 0; i < ecc; i++) {
    const alpha = power(i);
    const value = block.reduce((acc, codeword) => gfMultiply(acc, alpha) ^ codeword, 0);
    if (value !== 0) {
      return false;
    }
  }
  return true;
}

function deinterleave(codewords: readonly number[], version: number): number[] {
  const { blocks, eccPerBlock } = blockLayout(version);
  const shortBlocks = blocks - (codewords.length % blocks);
  const shortLength = Math.floor(codewords.length / blocks);
  const all: number[][] = Array.from({ length: blocks }, () => []);
  let index = 0;
  for (let i = 0; i < shortLength - eccPerBlock; i++) {
    all.forEach((block) => block.push(codewords[index++]!));
  }
  for (let j = shortBlocks; j < blocks; j++) {
    all[j]!.push(codewords[index++]!);
  }
  for (let i = 0; i < eccPerBlock; i++) {
    all.forEach((block) => block.push(codewords[index++]!));
  }
  all.forEach((block) => {
    expect(syndromesAreZero(block, eccPerBlock)).toBe(true);
  });
  return all.flatMap((block) => block.slice(0, block.length - eccPerBlock));
}

function decodeBytes(data: readonly number[], version: number): string {
  const bits = data.flatMap((value) =>
    Array.from({ length: 8 }, (_v, i) => (value >>> (7 - i)) & 1),
  );
  let position = 0;
  const read = (length: number): number => {
    let value = 0;
    for (let i = 0; i < length; i++) {
      value = (value << 1) | bits[position++]!;
    }
    return value;
  };
  expect(read(4)).toBe(0b0100);
  const length = read(version <= 9 ? 8 : 16);
  const bytes = Uint8Array.from({ length }, () => read(8));
  return new TextDecoder().decode(bytes);
}

function decode(matrix: QrMatrix): string {
  const { level, mask } = readFormat(matrix);
  expect(level).toBe(0);
  expect(mask).toBe(matrix.mask);
  if (matrix.version >= 7) {
    let bits = 0;
    for (let i = 0; i < 18; i++) {
      const x = matrix.size - 11 + (i % 3);
      const y = Math.floor(i / 3);
      bits |= (matrix.modules[y]![x]! ? 1 : 0) << i;
    }
    expect(bits).toBe(versionBits(matrix.version));
  }
  return decodeBytes(deinterleave(readCodewords(matrix, mask), matrix.version), matrix.version);
}

function finderAt(matrix: QrMatrix, left: number, top: number): boolean {
  for (let dy = 0; dy < 7; dy++) {
    for (let dx = 0; dx < 7; dx++) {
      const ring = Math.max(Math.abs(dx - 3), Math.abs(dy - 3));
      if (matrix.modules[top + dy]![left + dx] !== (ring !== 2)) {
        return false;
      }
    }
  }
  return true;
}

describe('QR encoder', () => {
  it.each([
    'https://books.example.org/opds/v2/libraries/1',
    'http://192.168.1.20:8080/opds/v1.2/libraries/42',
    'https://example.org/',
    `https://example.org/${'a'.repeat(120)}`,
    `https://example.org/${'é'.repeat(300)}`,
  ])('round trips %s', (text) => {
    const matrix = encodeQr(text);
    expect(matrix.size).toBe(matrix.version * 4 + 17);
    expect(finderAt(matrix, 0, 0)).toBe(true);
    expect(finderAt(matrix, matrix.size - 7, 0)).toBe(true);
    expect(finderAt(matrix, 0, matrix.size - 7)).toBe(true);
    expect(decode(matrix)).toBe(text);
  });

  it('uses the smallest version that fits', () => {
    expect(encodeQr('https://example.org/').version).toBe(2);
    expect(encodeQr('x'.repeat(14)).version).toBe(1);
    expect(encodeQr('x'.repeat(15)).version).toBe(2);
  });

  it('places alignment patterns per the standard', () => {
    expect(alignmentPositions(1)).toEqual([]);
    expect(alignmentPositions(2)).toEqual([6, 18]);
    expect(alignmentPositions(7)).toEqual([6, 22, 38]);
    expect(alignmentPositions(32)).toEqual([6, 34, 60, 86, 112, 138]);
  });

  it('matches the published version 7 information bits', () => {
    expect(versionBits(7)).toBe(0x07c94);
  });

  it('rejects text that cannot fit', () => {
    expect(() => encodeQr('x'.repeat(3000))).toThrow(RangeError);
  });
});

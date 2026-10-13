const ECC_PER_BLOCK_M = [
  -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28,
  28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28,
];

const BLOCKS_M = [
  -1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25,
  26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49,
];

const MAX_VERSION = 40;

export function bit(value: number, index: number): boolean {
  return ((value >>> index) & 1) !== 0;
}

export function at<T>(values: readonly T[], index: number): T {
  const value = values[index];
  if (value === undefined) {
    throw new RangeError(`Index ${String(index)} is out of range.`);
  }
  return value;
}

export function gfMultiply(x: number, y: number): number {
  let z = 0;
  for (let i = 7; i >= 0; i--) {
    z = (z << 1) ^ ((z >>> 7) * 0x11d);
    z ^= ((y >>> i) & 1) * x;
  }
  return z & 0xff;
}

function reedSolomonDivisor(degree: number): number[] {
  const result = new Array<number>(degree).fill(0);
  result[degree - 1] = 1;
  let root = 1;
  for (let i = 0; i < degree; i++) {
    for (let j = 0; j < result.length; j++) {
      result[j] = gfMultiply(at(result, j), root);
      if (j + 1 < result.length) {
        result[j] = at(result, j) ^ at(result, j + 1);
      }
    }
    root = gfMultiply(root, 0x02);
  }
  return result;
}

function reedSolomonRemainder(data: readonly number[], divisor: readonly number[]): number[] {
  const result = new Array<number>(divisor.length).fill(0);
  for (const value of data) {
    const factor = value ^ (result.shift() ?? 0);
    result.push(0);
    divisor.forEach((coefficient, index) => {
      result[index] = at(result, index) ^ gfMultiply(coefficient, factor);
    });
  }
  return result;
}

export function rawDataModules(version: number): number {
  let result = (16 * version + 128) * version + 64;
  if (version >= 2) {
    const alignments = Math.floor(version / 7) + 2;
    result -= (25 * alignments - 10) * alignments - 55;
    if (version >= 7) {
      result -= 36;
    }
  }
  return result;
}

export function blockLayout(version: number): { blocks: number; eccPerBlock: number } {
  return { blocks: at(BLOCKS_M, version), eccPerBlock: at(ECC_PER_BLOCK_M, version) };
}

function dataCodewords(version: number): number {
  const { blocks, eccPerBlock } = blockLayout(version);
  return Math.floor(rawDataModules(version) / 8) - blocks * eccPerBlock;
}

function countBits(version: number): number {
  return version <= 9 ? 8 : 16;
}

export function chooseVersion(length: number): number {
  for (let version = 1; version <= MAX_VERSION; version++) {
    if (4 + countBits(version) + length * 8 <= dataCodewords(version) * 8) {
      return version;
    }
  }
  throw new RangeError('The text is too long for a QR code.');
}

export function encodeData(bytes: Uint8Array, version: number): number[] {
  const bits: number[] = [];
  const append = (value: number, length: number): void => {
    for (let i = length - 1; i >= 0; i--) {
      bits.push((value >>> i) & 1);
    }
  };
  append(0b0100, 4);
  append(bytes.length, countBits(version));
  bytes.forEach((value) => {
    append(value, 8);
  });
  const capacity = dataCodewords(version) * 8;
  append(0, Math.min(4, capacity - bits.length));
  append(0, (8 - (bits.length % 8)) % 8);
  for (let pad = 0xec; bits.length < capacity; pad ^= 0xec ^ 0x11) {
    append(pad, 8);
  }
  const codewords: number[] = [];
  for (let i = 0; i < bits.length; i += 8) {
    codewords.push(bits.slice(i, i + 8).reduce((acc, value) => (acc << 1) | value, 0));
  }
  return codewords;
}

export function interleave(data: readonly number[], version: number): number[] {
  const { blocks, eccPerBlock } = blockLayout(version);
  const raw = Math.floor(rawDataModules(version) / 8);
  const shortBlocks = blocks - (raw % blocks);
  const shortLength = Math.floor(raw / blocks);
  const divisor = reedSolomonDivisor(eccPerBlock);
  const all: number[][] = [];
  let offset = 0;
  for (let i = 0; i < blocks; i++) {
    const length = shortLength - eccPerBlock + (i < shortBlocks ? 0 : 1);
    const block = data.slice(offset, offset + length);
    offset += length;
    const ecc = reedSolomonRemainder(block, divisor);
    if (i < shortBlocks) {
      block.push(0);
    }
    all.push([...block, ...ecc]);
  }
  const result: number[] = [];
  for (let i = 0; i < shortLength + 1; i++) {
    all.forEach((block, j) => {
      if (i !== shortLength - eccPerBlock || j >= shortBlocks) {
        result.push(at(block, i));
      }
    });
  }
  return result;
}

import { at, bit, chooseVersion, encodeData, interleave } from './codewords';

export { blockLayout, gfMultiply, rawDataModules } from './codewords';

const FORMAT_LEVEL_M = 0;

export interface QrMatrix {
  version: number;
  size: number;
  mask: number;
  modules: readonly (readonly boolean[])[];
}

export function alignmentPositions(version: number): number[] {
  if (version === 1) {
    return [];
  }
  const count = Math.floor(version / 7) + 2;
  const size = version * 4 + 17;
  const step = version === 32 ? 26 : Math.ceil((version * 4 + 4) / (count * 2 - 2)) * 2;
  const result = [6];
  for (let position = size - 7; result.length < count; position -= step) {
    result.splice(1, 0, position);
  }
  return result;
}

function formatBits(mask: number): number {
  const data = (FORMAT_LEVEL_M << 3) | mask;
  let remainder = data;
  for (let i = 0; i < 10; i++) {
    remainder = (remainder << 1) ^ ((remainder >>> 9) * 0x537);
  }
  return ((data << 10) | remainder) ^ 0x5412;
}

class Grid {
  readonly size: number;
  readonly modules: boolean[][];
  readonly reserved: boolean[][];

  constructor(size: number) {
    this.size = size;
    this.modules = Array.from({ length: size }, () => new Array<boolean>(size).fill(false));
    this.reserved = Array.from({ length: size }, () => new Array<boolean>(size).fill(false));
  }

  set(x: number, y: number, dark: boolean): void {
    at(this.modules, y)[x] = dark;
    at(this.reserved, y)[x] = true;
  }

  get(x: number, y: number): boolean {
    return at(at(this.modules, y), x);
  }

  isReserved(x: number, y: number): boolean {
    return at(at(this.reserved, y), x);
  }

  flip(x: number, y: number): void {
    at(this.modules, y)[x] = !this.get(x, y);
  }
}

function drawFinder(grid: Grid, cx: number, cy: number): void {
  for (let dy = -4; dy <= 4; dy++) {
    for (let dx = -4; dx <= 4; dx++) {
      const distance = Math.max(Math.abs(dx), Math.abs(dy));
      const x = cx + dx;
      const y = cy + dy;
      if (x >= 0 && x < grid.size && y >= 0 && y < grid.size) {
        grid.set(x, y, distance !== 2 && distance !== 4);
      }
    }
  }
}

function drawAlignment(grid: Grid, cx: number, cy: number): void {
  for (let dy = -2; dy <= 2; dy++) {
    for (let dx = -2; dx <= 2; dx++) {
      grid.set(cx + dx, cy + dy, Math.max(Math.abs(dx), Math.abs(dy)) !== 1);
    }
  }
}

function drawFormat(grid: Grid, mask: number): void {
  const bits = formatBits(mask);
  const size = grid.size;
  for (let i = 0; i <= 5; i++) {
    grid.set(8, i, bit(bits, i));
  }
  grid.set(8, 7, bit(bits, 6));
  grid.set(8, 8, bit(bits, 7));
  grid.set(7, 8, bit(bits, 8));
  for (let i = 9; i < 15; i++) {
    grid.set(14 - i, 8, bit(bits, i));
  }
  for (let i = 0; i < 8; i++) {
    grid.set(size - 1 - i, 8, bit(bits, i));
  }
  for (let i = 8; i < 15; i++) {
    grid.set(8, size - 15 + i, bit(bits, i));
  }
  grid.set(8, size - 8, true);
}

export function versionBits(version: number): number {
  let remainder = version;
  for (let i = 0; i < 12; i++) {
    remainder = (remainder << 1) ^ ((remainder >>> 11) * 0x1f25);
  }
  return (version << 12) | remainder;
}

function drawVersion(grid: Grid, version: number): void {
  if (version < 7) {
    return;
  }
  const bits = versionBits(version);
  for (let i = 0; i < 18; i++) {
    const a = grid.size - 11 + (i % 3);
    const b = Math.floor(i / 3);
    grid.set(a, b, bit(bits, i));
    grid.set(b, a, bit(bits, i));
  }
}

export function functionPatterns(version: number): Grid {
  const grid = new Grid(version * 4 + 17);
  for (let i = 0; i < grid.size; i++) {
    grid.set(6, i, i % 2 === 0);
    grid.set(i, 6, i % 2 === 0);
  }
  drawFinder(grid, 3, 3);
  drawFinder(grid, grid.size - 4, 3);
  drawFinder(grid, 3, grid.size - 4);
  const positions = alignmentPositions(version);
  const last = positions.length - 1;
  positions.forEach((y, i) => {
    positions.forEach((x, j) => {
      const corner = (i === 0 && j === 0) || (i === 0 && j === last) || (i === last && j === 0);
      if (!corner) {
        drawAlignment(grid, x, y);
      }
    });
  });
  drawFormat(grid, 0);
  drawVersion(grid, version);
  return grid;
}

function columnPairOrder(grid: Grid, column: number): [number, number][] {
  const order: [number, number][] = [];
  const upward = ((column + 1) & 2) === 0;
  for (let vertical = 0; vertical < grid.size; vertical++) {
    const y = upward ? grid.size - 1 - vertical : vertical;
    for (const x of [column, column - 1]) {
      if (!grid.isReserved(x, y)) {
        order.push([x, y]);
      }
    }
  }
  return order;
}

export function dataModuleOrder(grid: Grid): [number, number][] {
  const order: [number, number][] = [];
  for (let right = grid.size - 1; right >= 1; right -= 2) {
    const column = right <= 6 ? right - 1 : right;
    order.push(...columnPairOrder(grid, column));
  }
  return order;
}

export function maskApplies(mask: number, x: number, y: number): boolean {
  switch (mask) {
    case 0:
      return (x + y) % 2 === 0;
    case 1:
      return y % 2 === 0;
    case 2:
      return x % 3 === 0;
    case 3:
      return (x + y) % 3 === 0;
    case 4:
      return (Math.floor(x / 3) + Math.floor(y / 2)) % 2 === 0;
    case 5:
      return ((x * y) % 2) + ((x * y) % 3) === 0;
    case 6:
      return (((x * y) % 2) + ((x * y) % 3)) % 2 === 0;
    default:
      return (((x + y) % 2) + ((x * y) % 3)) % 2 === 0;
  }
}

function applyMask(grid: Grid, order: readonly [number, number][], mask: number): void {
  order.forEach(([x, y]) => {
    if (maskApplies(mask, x, y)) {
      grid.flip(x, y);
    }
  });
}

function runPenalty(line: readonly boolean[]): number {
  let penalty = 0;
  let run = 1;
  for (let i = 1; i <= line.length; i++) {
    if (i < line.length && line[i] === line[i - 1]) {
      run += 1;
    } else {
      penalty += run >= 5 ? run - 2 : 0;
      run = 1;
    }
  }
  const text = line.map((dark) => (dark ? '1' : '0')).join('');
  for (const pattern of ['10111010000', '00001011101']) {
    for (let index = text.indexOf(pattern); index >= 0; index = text.indexOf(pattern, index + 1)) {
      penalty += 40;
    }
  }
  return penalty;
}

function penalty(grid: Grid): number {
  let total = 0;
  let dark = 0;
  for (let y = 0; y < grid.size; y++) {
    const row = at(grid.modules, y);
    total += runPenalty(row);
    total += runPenalty(grid.modules.map((line) => at(line, y)));
    row.forEach((value, x) => {
      dark += value ? 1 : 0;
      if (x + 1 < grid.size && y + 1 < grid.size) {
        const same =
          value === grid.get(x + 1, y) &&
          value === grid.get(x, y + 1) &&
          value === grid.get(x + 1, y + 1);
        total += same ? 3 : 0;
      }
    });
  }
  const area = grid.size * grid.size;
  return total + Math.floor(Math.abs(dark * 20 - area * 10) / area) * 10;
}

export function encodeQr(text: string): QrMatrix {
  const bytes = new TextEncoder().encode(text);
  const version = chooseVersion(bytes.length);
  const codewords = interleave(encodeData(bytes, version), version);
  const grid = functionPatterns(version);
  const order = dataModuleOrder(grid);
  order.forEach(([x, y], index) => {
    const value = codewords[index >>> 3] ?? 0;
    at(grid.modules, y)[x] = bit(value, 7 - (index & 7));
  });
  let best = 0;
  let bestPenalty = Number.POSITIVE_INFINITY;
  for (let mask = 0; mask < 8; mask++) {
    applyMask(grid, order, mask);
    drawFormat(grid, mask);
    const score = penalty(grid);
    if (score < bestPenalty) {
      best = mask;
      bestPenalty = score;
    }
    applyMask(grid, order, mask);
  }
  applyMask(grid, order, best);
  drawFormat(grid, best);
  return {
    version,
    size: grid.size,
    mask: best,
    modules: grid.modules.map((row) => [...row]),
  };
}

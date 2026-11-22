export interface WordMarks {
  starts: number[];
  lengths: number[];
  ends: number[];
  weight: number;
}

const WORD = /\S+/g;
const SPOKEN_SYMBOLS = new Set(['%', '£', '$', '€', '¥', '&', '+', '=', '°', '§']);
const TRAILING = /["'”’)\]]+$/;
const WORD_GAP = 1;
const CLAUSE_PAUSE = 3;
const SENTENCE_PAUSE = 5;
const DIGIT_LETTERS = 4;
const SYMBOL_LETTERS = 6;

function letters(word: string): number {
  let count = 0;
  for (const char of word) {
    if (/\p{L}/u.test(char)) {
      count += 1;
    } else if (/\p{N}/u.test(char)) {
      count += DIGIT_LETTERS;
    } else if (SPOKEN_SYMBOLS.has(char)) {
      count += SYMBOL_LETTERS;
    }
  }
  return Math.max(1, count);
}

function pauseAfter(word: string): number {
  const last = word.replace(TRAILING, '').at(-1) ?? '';
  if (',;:'.includes(last)) {
    return CLAUSE_PAUSE;
  }
  return '.!?…'.includes(last) ? SENTENCE_PAUSE : 0;
}

export function wordMarks(text: string): WordMarks {
  const marks: WordMarks = { starts: [], lengths: [], ends: [], weight: 0 };
  const words = [...text.matchAll(WORD)];
  words.forEach((match, index) => {
    const last = index === words.length - 1;
    marks.weight += letters(match[0]) + WORD_GAP + (last ? 0 : pauseAfter(match[0]));
    marks.starts.push(match.index);
    marks.lengths.push(match[0].length);
    marks.ends.push(marks.weight);
  });
  return marks;
}

export function markAt(marks: WordMarks, fraction: number): number {
  if (marks.ends.length === 0) {
    return -1;
  }
  const target = Math.min(1, Math.max(0, fraction)) * marks.weight;
  let low = 0;
  let high = marks.ends.length - 1;
  while (low < high) {
    const mid = (low + high) >> 1;
    if ((marks.ends[mid] ?? 0) <= target) {
      low = mid + 1;
    } else {
      high = mid;
    }
  }
  return low;
}

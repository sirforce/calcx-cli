import { arithmetic, mathFunctions, percentages, statistics } from './arithmetic.js';
import { finance } from './finance.js';
import { bases, combinatorics, numberTheory } from './integers.js';
import { calculus, expressions, geometry, random, units } from './misc.js';
import { sequences } from './sequences.js';
import { CATEGORIES, type Category, type Operation } from './types.js';

export const OPERATIONS: readonly Operation[] = [
  ...arithmetic,
  ...mathFunctions,
  ...statistics,
  ...percentages,
  ...finance,
  ...numberTheory,
  ...combinatorics,
  ...sequences,
  ...bases,
  ...geometry,
  ...units,
  ...calculus,
  ...random,
  ...expressions,
];

/** Words that are commands, not operations, so no operation may use them. */
export const COMMANDS = ['help', 'list', 'units', 'completion', 'version', 'batch'] as const;

/** Operations that existed in calc 1.x and were replaced, with the message to show instead. */
export const REMOVED: Readonly<Record<string, string>> = {
  seed: "'seed' was replaced by the global --seed option, which works for one whole run: calc --seed 42 randomlist 5",
};

const byName = new Map<string, Operation>();
for (const op of OPERATIONS) {
  for (const key of [op.name, ...(op.aliases ?? [])]) {
    if (byName.has(key)) throw new Error(`Duplicate operation name or alias: ${key}`);
    if ((COMMANDS as readonly string[]).includes(key)) throw new Error(`Operation name clashes with a command: ${key}`);
    byName.set(key, op);
  }
}

export const findOperation = (name: string): Operation | undefined => byName.get(name.toLowerCase());

/** Every name and alias, for completion. */
export const operationNames = (): string[] => [...byName.keys()].sort();

export function operationsByCategory(): Array<[Category, Operation[]]> {
  return CATEGORIES.map((c) => [c, OPERATIONS.filter((op) => op.category === c)] as [Category, Operation[]]).filter(
    ([, ops]) => ops.length > 0,
  );
}

/** Names that look like a typo of the input (Damerau–Levenshtein distance), for "did you mean" hints. */
export function similarOperations(name: string): string[] {
  const lower = name.toLowerCase();
  const distance = (a: string, b: string): number => {
    const d = Array.from({ length: a.length + 1 }, (_, i) => [i, ...Array<number>(b.length).fill(0)]);
    for (let j = 1; j <= b.length; j++) d[0][j] = j;
    for (let i = 1; i <= a.length; i++) {
      for (let j = 1; j <= b.length; j++) {
        d[i][j] = Math.min(d[i - 1][j] + 1, d[i][j - 1] + 1, d[i - 1][j - 1] + (a[i - 1] === b[j - 1] ? 0 : 1));
        // A swap of two neighbouring letters (mena → mean) counts as one edit.
        if (i > 1 && j > 1 && a[i - 1] === b[j - 2] && a[i - 2] === b[j - 1]) d[i][j] = Math.min(d[i][j], d[i - 2][j - 2] + 1);
      }
    }
    return d[a.length][b.length];
  };
  return operationNames()
    .map((n) => [n, distance(lower, n)] as const)
    .filter(([n, d]) => d <= Math.max(1, Math.floor(Math.max(lower.length, n.length) / 3)) || (lower.length >= 3 && n.startsWith(lower)))
    .sort((a, b) => a[1] - b[1])
    .slice(0, 3)
    .map(([n]) => n);
}

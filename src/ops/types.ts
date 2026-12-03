import type { Context } from '../core/context.js';
import type { Value } from '../core/value.js';

export const CATEGORIES = [
  'Arithmetic',
  'Math functions',
  'Statistics',
  'Percentages',
  'Finance',
  'Number theory',
  'Combinatorics',
  'Sequences & series',
  'Number bases',
  'Geometry',
  'Units',
  'Calculus',
  'Random',
  'Expressions',
] as const;
export type Category = (typeof CATEGORIES)[number];

/**
 * How an argument is read from the command line.
 * - number:   a double; any expression is accepted ("0.065/12", "2pi", "sqrt(2)")
 * - integer:  an exact integer of any size (bigint); decimal, 0x, 0b, 0o, underscores, or an expression
 *             with an integer value
 * - count:    a non-negative safe integer (a number of terms, n in n!, …)
 * - text:     taken as is (unit names, a function of x, a series type…)
 */
export type ParamKind = 'number' | 'integer' | 'count' | 'text';

export interface Param {
  readonly name: string;
  readonly kind: ParamKind;
  readonly optional?: boolean;
  /** Collects all remaining arguments (only the last parameter). */
  readonly variadic?: boolean;
  /** Minimum count for a variadic parameter (default 1). */
  readonly min?: number;
  /** Values offered by shell completion and listed in help. */
  readonly choices?: readonly string[];
}

export interface Flag {
  /** Long name without dashes, e.g. "sequence". */
  readonly name: string;
  readonly summary: string;
  /** Older or shorter spellings, without dashes ("int" for "integer"). */
  readonly aliases?: readonly string[];
}

export type ArgValue = number | bigint | string | number[] | bigint[] | string[] | undefined;

export interface Invocation {
  readonly args: readonly ArgValue[];
  readonly flags: ReadonlySet<string>;
  readonly ctx: Context;
}

/**
 * How piped stdin feeds an operation when it's given no arguments:
 * - list: every number read becomes the variadic argument (seq 100 | calc mean)
 * - each: the operation runs once per number, printing one result per line (seq 5 | calc sqrt)
 * - none: stdin is not read
 */
export type StdinMode = 'list' | 'each' | 'none';

export interface Operation {
  readonly name: string;
  readonly aliases?: readonly string[];
  readonly category: Category;
  readonly summary: string;
  /** Extra paragraphs for `calc help <op>`. */
  readonly details?: string;
  readonly params: readonly Param[];
  readonly flags?: readonly Flag[];
  /** [command line, expected output] pairs. Every example is executed by the test suite. */
  readonly examples: ReadonlyArray<readonly [string, string]>;
  readonly stdin: StdinMode;
  /** True for operations that answer yes/no; --check turns the answer into the exit code. */
  readonly predicate?: boolean;
  readonly run: (inv: Invocation) => Value;
}

/** Builds the usage line from the parameters: "convert <value> <from> <to>", "mean <x>...". */
export function usageOf(op: Operation): string {
  const parts = op.params.map((p) => {
    const dots = p.variadic ? '...' : '';
    return p.optional ? `[${p.name}${dots}]` : `<${p.name}>${dots}`;
  });
  const flags = (op.flags ?? []).map((f) => `[--${f.name}]`);
  return [op.name, ...flags, ...parts].join(' ');
}

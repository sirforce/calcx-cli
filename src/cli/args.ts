import { usageError } from '../core/errors.js';
import { INPUT_FORMATS, type InputFormat } from '../input/numbers.js';

export type OutputMode = 'auto' | 'text' | 'raw' | 'json';
export const OUTPUT_MODES: readonly OutputMode[] = ['auto', 'text', 'raw', 'json'];

export interface GlobalOptions {
  output?: OutputMode;
  precision?: number;
  fullPrecision: boolean;
  group: boolean;
  base?: number;
  angle?: 'rad' | 'deg';
  seed?: string;
  check: boolean;
  file?: string;
  input?: string;
  inputFormat?: InputFormat;
  column?: string;
  field?: string;
  delimiter?: string;
  skipInvalid: boolean;
  noColor: boolean;
  help: boolean;
  version: boolean;
}

export interface ParsedArgs {
  readonly options: GlobalOptions;
  readonly positionals: string[];
  /** Long options that aren't global, e.g. --sequence; validated against the operation later. */
  readonly opFlags: string[];
}

interface OptionSpec {
  readonly long: string;
  readonly short?: string;
  readonly value?: string; // value placeholder, for options that take one
  readonly summary: string;
  readonly env?: string;
  readonly hidden?: boolean;
  readonly apply: (o: GlobalOptions, value: string) => void;
}

const parseIntIn = (value: string, flag: string, min: number, max: number): number => {
  if (!/^\d+$/.test(value) || Number(value) < min || Number(value) > max) {
    throw usageError(`${flag} must be a whole number from ${min} to ${max}, got '${value}'`);
  }
  return Number(value);
};

const oneOf = <T extends string>(value: string, flag: string, allowed: readonly T[]): T => {
  const v = value.toLowerCase() as T;
  if (!allowed.includes(v)) throw usageError(`${flag} must be one of ${allowed.join(', ')}; got '${value}'`);
  return v;
};

/** Global options, in the order help lists them. */
export const OPTIONS: readonly OptionSpec[] = [
  {
    long: 'output',
    short: 'o',
    value: 'mode',
    env: 'CALC_OUTPUT',
    summary: 'auto (text on a terminal, raw when piped), text, raw or json',
    apply: (o, v) => (o.output = oneOf(v, '--output', OUTPUT_MODES)),
  },
  {
    long: 'precision',
    short: 'p',
    value: 'digits',
    env: 'CALC_PRECISION',
    summary: 'Round results to this many decimal places (0–100)',
    apply: (o, v) => (o.precision = parseIntIn(v, '--precision', 0, 100)),
  },
  { long: 'full-precision', summary: 'Print every digit of the double, not 15 significant digits', apply: (o) => (o.fullPrecision = true) },
  { long: 'group', summary: 'Separate thousands with commas: 1,234,567.89', apply: (o) => (o.group = true) },
  {
    long: 'base',
    value: 'n',
    summary: 'Print integer results in base 2–36 (0b, 0o, 0x prefixes for 2, 8, 16)',
    apply: (o, v) => (o.base = parseIntIn(v, '--base', 2, 36)),
  },
  { long: 'hex', summary: 'Same as --base 16', apply: (o) => (o.base = 16) },
  { long: 'bin', summary: 'Same as --base 2', apply: (o) => (o.base = 2) },
  { long: 'oct', summary: 'Same as --base 8', apply: (o) => (o.base = 8) },
  { long: 'degrees', short: 'd', env: 'CALC_ANGLE=deg', summary: 'Angles in degrees for trigonometry', apply: (o) => (o.angle = 'deg') },
  { long: 'radians', summary: 'Angles in radians (the default)', apply: (o) => (o.angle = 'rad') },
  { long: 'seed', value: 'value', summary: 'Seed random operations so they repeat exactly', apply: (o, v) => (o.seed = v) },
  { long: 'check', summary: 'Print nothing; exit 0 if the result is true or non-zero, 1 if false or zero', apply: (o) => (o.check = true) },
  {
    long: 'file',
    short: 'f',
    value: 'path',
    summary: "Evaluate the lines of a file ('-' for stdin), one result per line",
    apply: (o, v) => (o.file = v),
  },
  {
    long: 'input',
    short: 'i',
    value: 'path',
    summary: "Read the operation's numbers from a file ('-' for stdin)",
    apply: (o, v) => (o.input = v),
  },
  {
    long: 'input-format',
    value: 'format',
    summary: 'text, csv, tsv, json or jsonl (default: from the file extension, else text)',
    apply: (o, v) => (o.inputFormat = oneOf(v, '--input-format', INPUT_FORMATS)),
  },
  { long: 'column', value: 'name|n', summary: 'CSV/TSV column by header name or number (from 1)', apply: (o, v) => (o.column = v) },
  { long: 'field', value: 'name', summary: 'JSON field holding the numbers (dots for nested fields)', apply: (o, v) => (o.field = v) },
  {
    long: 'delimiter',
    value: 'char',
    summary: 'Separator for text or CSV input (default: whitespace, commas, semicolons)',
    apply: (o, v) => (o.delimiter = v === '\\t' ? '\t' : v),
  },
  { long: 'skip-invalid', summary: 'Ignore input values that are not numbers', apply: (o) => (o.skipInvalid = true) },
  { long: 'no-color', summary: 'Never use color (also NO_COLOR)', apply: (o) => (o.noColor = true) },
  { long: 'help', short: 'h', summary: 'Show help', apply: (o) => (o.help = true) },
  { long: 'version', short: 'V', summary: 'Show the version', apply: (o) => (o.version = true) },
  // Accepted for calc 1.x `batch` compatibility.
  { long: 'format', value: 'format', hidden: true, summary: '', apply: (o, v) => (o.inputFormat = oneOf(v, '--format', INPUT_FORMATS)) },
];

const byLong = new Map(OPTIONS.map((s) => [s.long, s]));
const byShort = new Map(OPTIONS.filter((s) => s.short).map((s) => [s.short!, s]));

export function defaultOptions(): GlobalOptions {
  return { fullPrecision: false, group: false, check: false, skipInvalid: false, noColor: false, help: false, version: false };
}

/** Environment defaults (flags override them). */
export function applyEnvironment(o: GlobalOptions, env: Readonly<Record<string, string | undefined>>): void {
  const take = (name: string, flag: string, apply: (v: string) => void): void => {
    const v = env[name];
    if (v === undefined || v === '') return;
    try {
      apply(v);
    } catch (e) {
      throw usageError(`Invalid ${name}: ${(e as Error).message.replace(flag, 'value')}`);
    }
  };
  take('CALC_OUTPUT', '--output', (v) => byLong.get('output')!.apply(o, v));
  take('CALC_PRECISION', '--precision', (v) => byLong.get('precision')!.apply(o, v));
  take('CALC_ANGLE', '--angle', (v) => (o.angle = oneOf(v, '--angle', ['rad', 'deg'] as const)));
}

/** A token that is a value even though it starts with '-': a negative number or expression (-5, -.5, -pi, -x^2). */
const looksLikeValue = (token: string): boolean => /^-[\d.]/.test(token) || (/^-[^-]/.test(token) && !byShort.has(token.slice(1)));

/**
 * Parses the command line. Options may appear anywhere (before or after the operation); "--" ends options.
 * Negative numbers and expressions such as -5 or -pi are values, not options.
 */
export function parseArgs(argv: readonly string[], options = defaultOptions()): ParsedArgs {
  const positionals: string[] = [];
  const opFlags: string[] = [];
  for (let i = 0; i < argv.length; i++) {
    const token = argv[i];
    if (token === '--') {
      positionals.push(...argv.slice(i + 1));
      break;
    }
    if (token === '-' || !token.startsWith('-') || (!token.startsWith('--') && looksLikeValue(token))) {
      positionals.push(token);
      continue;
    }
    let spec: OptionSpec | undefined;
    let inline: string | undefined;
    if (token.startsWith('--')) {
      const eq = token.indexOf('=');
      const name = eq === -1 ? token.slice(2) : token.slice(2, eq);
      inline = eq === -1 ? undefined : token.slice(eq + 1);
      spec = byLong.get(name);
      if (!spec) {
        if (inline !== undefined) throw usageError(`Unknown option --${name}`, "Run 'calc --help' for options.");
        opFlags.push(name);
        continue;
      }
    } else {
      spec = byShort.get(token.slice(1));
    }
    if (!spec) throw usageError(`Unknown option ${token}`, "Run 'calc --help' for options.");
    if (spec.value) {
      const value = inline ?? argv[++i];
      if (value === undefined) throw usageError(`--${spec.long} needs a value <${spec.value}>`);
      spec.apply(options, value);
    } else {
      if (inline !== undefined) throw usageError(`--${spec.long} doesn't take a value`);
      spec.apply(options, '');
    }
  }
  return { options, positionals, opFlags };
}

import { calcError } from './errors.js';

/** A labelled point or vector, e.g. a midpoint. */
export interface PointValue {
  readonly kind: 'point';
  readonly coords: readonly number[];
}

/** Named fields, e.g. the summary from `calc stats`. Order is preserved. */
export interface RecordValue {
  readonly kind: 'record';
  readonly fields: ReadonlyArray<readonly [string, Value]>;
}

/**
 * Every result calc can produce. Integers that must stay exact (factorials, big primes, modpow…) are
 * `bigint`; everything else numeric is an IEEE-754 double.
 */
export type Value = number | bigint | boolean | string | readonly Value[] | PointValue | RecordValue;

export const point = (...coords: number[]): PointValue => ({ kind: 'point', coords });
export const record = (fields: Array<readonly [string, Value]>): RecordValue => ({ kind: 'record', fields });

export const isPoint = (v: Value): v is PointValue => typeof v === 'object' && !Array.isArray(v) && (v as PointValue).kind === 'point';
export const isRecord = (v: Value): v is RecordValue => typeof v === 'object' && !Array.isArray(v) && (v as RecordValue).kind === 'record';
export const isList = (v: Value): v is readonly Value[] => Array.isArray(v);

/** Throws if any number inside the value is NaN or infinite, so a bad result never reaches a script. */
export function assertFinite(value: Value): void {
  if (typeof value === 'number') {
    if (Number.isNaN(value)) throw calcError('The result is undefined (not a number)');
    if (!Number.isFinite(value)) throw calcError('The result is too large to represent (overflow)');
  } else if (isList(value)) {
    value.forEach(assertFinite);
  } else if (isPoint(value)) {
    value.coords.forEach(assertFinite);
  } else if (isRecord(value)) {
    value.fields.forEach(([, v]) => assertFinite(v));
  }
}

export interface FormatOptions {
  /** Fixed number of decimal places. */
  readonly precision?: number;
  /** Print the shortest exact round-trip representation instead of hiding floating-point noise. */
  readonly fullPrecision?: boolean;
  /** Insert thousands separators. */
  readonly group?: boolean;
  /** Print integers in this base (2–36). */
  readonly base?: number;
}

/** Significant digits shown by default: enough for any real use, few enough to hide 0.1 + 0.2 noise. */
const DEFAULT_SIGNIFICANT_DIGITS = 15;

const BASE_PREFIX: Record<number, string> = { 2: '0b', 8: '0o', 16: '0x' };

function groupDigits(s: string): string {
  // Only the integer part of a plain decimal is grouped; exponent forms are left alone.
  const match = /^(-?)(\d+)(\.\d+)?$/.exec(s);
  if (!match) return s;
  const [, sign, int, frac = ''] = match;
  return sign + int.replace(/\B(?=(\d{3})+(?!\d))/g, ',') + frac;
}

function formatInBase(n: bigint, base: number): string {
  const negative = n < 0n;
  const digits = (negative ? -n : n).toString(base);
  return (negative ? '-' : '') + (BASE_PREFIX[base] ?? '') + (base === 16 ? digits.toUpperCase() : digits);
}

/** Rounds away floating-point noise: 0.1 + 0.2 → 0.3, 1 - 0.9 → 0.1. */
export function clean(x: number): number {
  return x === 0 ? 0 : Number(x.toPrecision(DEFAULT_SIGNIFICANT_DIGITS));
}

export function formatNumber(x: number, opts: FormatOptions = {}): string {
  if (Number.isNaN(x)) return 'nan';
  if (!Number.isFinite(x)) return x > 0 ? 'inf' : '-inf';
  if (Object.is(x, -0)) x = 0;

  if (opts.base !== undefined && opts.base !== 10 && Number.isInteger(x) && Math.abs(x) <= Number.MAX_SAFE_INTEGER) {
    return formatInBase(BigInt(x), opts.base);
  }

  let s: string;
  if (opts.precision !== undefined && Math.abs(x) < 1e21) {
    s = x.toFixed(opts.precision);
    if (/^-0(\.0*)?$/.test(s)) s = s.slice(1); // -0.00 → 0.00
  } else if (opts.fullPrecision) {
    s = String(x);
  } else {
    s = String(clean(x));
  }
  s = s.replace('e+', 'e');
  return opts.group ? groupDigits(s) : s;
}

export function formatBigInt(n: bigint, opts: FormatOptions = {}): string {
  if (opts.base !== undefined && opts.base !== 10) return formatInBase(n, opts.base);
  let s = n.toString();
  if (opts.precision) s += `.${'0'.repeat(opts.precision)}`;
  return opts.group ? groupDigits(s) : s;
}

function formatScalar(v: Value, opts: FormatOptions): string {
  if (typeof v === 'number') return formatNumber(v, opts);
  if (typeof v === 'bigint') return formatBigInt(v, opts);
  if (typeof v === 'boolean') return v ? 'true' : 'false';
  if (typeof v === 'string') return v;
  return formatText(v, opts);
}

/** Human-readable form: lists on one line, points in parentheses, records as aligned rows. */
export function formatText(v: Value, opts: FormatOptions = {}): string {
  if (isList(v)) return v.map((item) => formatScalar(item, opts)).join(', ');
  if (isPoint(v)) return `(${v.coords.map((c) => formatNumber(c, opts)).join(', ')})`;
  if (isRecord(v)) {
    const width = Math.max(...v.fields.map(([k]) => k.length));
    return v.fields.map(([k, val]) => `${k.padEnd(width)}  ${formatScalar(val, opts)}`).join('\n');
  }
  return formatScalar(v, opts);
}

/**
 * Pipeline form: one list item per line, point coordinates separated by spaces, records as
 * `key<TAB>value` lines. Every line is a plain token that `sort -n`, `awk`, `xargs` and `read` understand.
 */
export function formatRaw(v: Value, opts: FormatOptions = {}): string {
  if (isList(v)) return v.map((item) => formatRaw(item, opts)).join('\n');
  if (isPoint(v)) return v.coords.map((c) => formatNumber(c, opts)).join(' ');
  if (isRecord(v)) return v.fields.map(([k, val]) => `${k}\t${formatRaw(val, opts)}`).join('\n');
  return formatScalar(v, opts);
}

export type JsonValue = number | string | boolean | null | JsonValue[] | { [key: string]: JsonValue };

/**
 * JSON form. Exact integers are JSON numbers while they are safe (|n| ≤ 2^53 − 1) and strings beyond that,
 * so no digits are ever lost. With --base, integers are strings such as "0xFF".
 */
export function toJson(v: Value, opts: FormatOptions = {}): JsonValue {
  const numeric = opts.base !== undefined && opts.base !== 10;
  if (typeof v === 'number') {
    if (numeric && Number.isInteger(v)) return formatNumber(v, opts);
    if (opts.precision !== undefined) return Number(v.toFixed(opts.precision));
    return opts.fullPrecision ? v : clean(v);
  }
  if (typeof v === 'bigint') {
    if (numeric) return formatBigInt(v, opts);
    return v >= -BigInt(Number.MAX_SAFE_INTEGER) && v <= BigInt(Number.MAX_SAFE_INTEGER) ? Number(v) : v.toString();
  }
  if (typeof v === 'boolean' || typeof v === 'string') return v;
  if (isList(v)) return v.map((item) => toJson(item, opts));
  if (isPoint(v)) return v.coords.map((c) => toJson(c, opts));
  const out: { [key: string]: JsonValue } = {};
  for (const [k, val] of (v as RecordValue).fields) out[k] = toJson(val, opts);
  return out;
}

/** Converts a value to a double for further arithmetic (e.g. storing `ans` in the REPL). */
export function toNumber(v: Value): number | undefined {
  if (typeof v === 'number') return v;
  if (typeof v === 'bigint') return Number(v);
  if (typeof v === 'boolean') return v ? 1 : 0;
  return undefined;
}

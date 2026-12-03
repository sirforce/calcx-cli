import { CalcError, usageError } from '../core/errors.js';
import type { Context } from '../core/context.js';
import { evaluateNumber } from '../expr/evaluate.js';
import { evaluateExactInteger } from '../expr/exact.js';
import { usageOf, type ArgValue, type Operation, type Param } from './types.js';

const INTEGER_LITERAL = /^([+-]?)(0[xX][0-9a-fA-F_]+|0[bB][01_]+|0[oO][0-7_]+|[0-9][0-9_]*)$/;

/** Parses an exact integer of any size. Accepts 0x/0b/0o prefixes and digit-group underscores. */
export function parseInteger(text: string, ctx: Context): bigint {
  const m = INTEGER_LITERAL.exec(text.trim());
  if (m && !/^_|_$|__/.test(m[2].replace(/^0[xXbBoO]/, ''))) {
    const digits = m[2].replace(/_/g, '');
    const n = BigInt(/^0[xXbBoO]/.test(digits) ? digits.slice(0, 2).toLowerCase() + digits.slice(2) : digits);
    return m[1] === '-' ? -n : n;
  }
  const exact = evaluateExactInteger(text, ctx);
  if (exact !== undefined) return exact;
  const x = evaluateNumber(text, ctx);
  if (!Number.isInteger(x)) throw usageError(`expected an integer, got ${x}`);
  if (!Number.isSafeInteger(x)) {
    throw usageError(`${text} is beyond 2^53, where a non-integer expression can't be exact`);
  }
  return BigInt(x);
}

export function parseCount(text: string, ctx: Context): number {
  const n = parseInteger(text, ctx);
  if (n < 0n) throw usageError(`expected a non-negative integer, got ${n}`);
  if (n > BigInt(Number.MAX_SAFE_INTEGER)) throw usageError(`${n} is too large`);
  return Number(n);
}

function convert(param: Param, text: string, ctx: Context): number | bigint | string {
  switch (param.kind) {
    case 'number':
      return evaluateNumber(text, ctx);
    case 'integer':
      return parseInteger(text, ctx);
    case 'count':
      return parseCount(text, ctx);
    case 'text':
      if (param.choices && !param.choices.includes(text.toLowerCase())) {
        throw usageError(`expected one of ${param.choices.join(', ')}; got '${text}'`);
      }
      return param.choices ? text.toLowerCase() : text;
  }
}

function describeCount(op: Operation): string {
  const required = op.params.filter((p) => !p.optional).reduce((n, p) => n + (p.variadic ? (p.min ?? 1) : 1), 0);
  const variadic = op.params.some((p) => p.variadic);
  const total = op.params.length;
  if (variadic) return `at least ${required} argument${required === 1 ? '' : 's'}`;
  if (required === total) return `${required} argument${required === 1 ? '' : 's'}`;
  return `${required} to ${total} arguments`;
}

/** Converts raw command-line arguments to typed values, checking the count against the parameters. */
export function bindArgs(op: Operation, raw: readonly string[], ctx: Context): ArgValue[] {
  const values: ArgValue[] = [];
  let i = 0;
  const fail = (message: string): never => {
    throw usageError(`${op.name}: ${message}`, `Usage: calc ${usageOf(op)}`);
  };
  const one = (param: Param, text: string): number | bigint | string => {
    try {
      return convert(param, text, ctx);
    } catch (e) {
      if (e instanceof CalcError) {
        throw new CalcError(`${op.name}: invalid <${param.name}> '${text}': ${lowerFirst(e.message)}`, e.exitCode, e.hint);
      }
      throw e;
    }
  };

  for (const param of op.params) {
    if (param.variadic) {
      const rest = raw.slice(i);
      if (rest.length < (param.optional ? 0 : (param.min ?? 1))) fail(`expected ${describeCount(op)}, got ${raw.length}`);
      values.push(rest.map((t) => one(param, t)) as number[] | bigint[] | string[]);
      i = raw.length;
    } else if (i < raw.length) {
      values.push(one(param, raw[i++]));
    } else if (param.optional) {
      values.push(undefined);
    } else {
      fail(`expected ${describeCount(op)}, got ${raw.length}`);
    }
  }
  if (i < raw.length) fail(`expected ${describeCount(op)}, got ${raw.length}`);
  return values;
}

const lowerFirst = (s: string): string => (/^[A-Z][a-z]/.test(s) ? s[0].toLowerCase() + s.slice(1) : s);

import { Limits, usageError } from '../core/errors.js';

export type TokenKind = 'number' | 'ident' | 'op' | '(' | ')' | ',' | ';' | '=';

export interface Token {
  readonly kind: TokenKind;
  readonly text: string;
  /** Numeric value, for number tokens. */
  readonly value?: number;
  /** 1-based column, for error messages. */
  readonly pos: number;
}

// Longest operators first, so "**" wins over "*" and "<=" over "<".
const OPERATORS = ['**', '<<', '>>', '<=', '>=', '==', '!=', '&&', '||', '+', '-', '*', '/', '%', '^', '!', '&', '|', '~', '<', '>'];

const DIGITS: Record<string, RegExp> = { x: /[0-9a-fA-F_]/, b: /[01_]/, o: /[0-7_]/ };

const isIdentStart = (c: string): boolean => /[A-Za-z_πτφ]/.test(c);
const isIdentPart = (c: string): boolean => /[A-Za-z0-9_πτφ]/.test(c);

/** Removes digit-group underscores, rejecting misplaced ones ("1__0", "_1", "1_"). */
function stripUnderscores(raw: string, pos: number): string {
  if (/^_|_$|__|_\.|\._|_[eE]|[eE][+-]?_/.test(raw)) throw usageError(`Misplaced '_' in number '${raw}' at position ${pos}`);
  return raw.replace(/_/g, '');
}

export function tokenize(source: string): Token[] {
  if (source.length > Limits.expressionLength) {
    throw usageError(`The expression is longer than ${Limits.expressionLength.toLocaleString('en-US')} characters`);
  }
  const tokens: Token[] = [];
  let i = 0;
  while (i < source.length) {
    const c = source[i];
    const pos = i + 1;

    if (/\s/.test(c)) {
      i++;
      continue;
    }

    // Comments run to the end of the line (useful in script files).
    if (c === '#') {
      while (i < source.length && source[i] !== '\n') i++;
      continue;
    }

    // Prefixed integers: 0x1F, 0b1010, 0o17.
    if (c === '0' && /[xXbBoO]/.test(source[i + 1] ?? '')) {
      const kind = source[i + 1].toLowerCase();
      let j = i + 2;
      while (j < source.length && DIGITS[kind].test(source[j])) j++;
      const raw = source.slice(i + 2, j);
      if (raw === '' || (j < source.length && isIdentPart(source[j]))) {
        throw usageError(
          `Invalid ${kind === 'x' ? 'hexadecimal' : kind === 'b' ? 'binary' : 'octal'} number '${source.slice(i, j + 1)}' at position ${pos}`,
        );
      }
      const digits = stripUnderscores(raw, pos);
      const big = BigInt((kind === 'x' ? '0x' : kind === 'b' ? '0b' : '0o') + digits);
      // Beyond 2^53 the double is approximate; integer contexts re-read the exact text (see exact.ts).
      tokens.push({ kind: 'number', text: source.slice(i, j), value: Number(big), pos });
      i = j;
      continue;
    }

    // Decimal numbers: 42, 3.14, .5, 1e-9, 1_000_000.
    if (/[0-9]/.test(c) || (c === '.' && /[0-9]/.test(source[i + 1] ?? ''))) {
      let j = i;
      while (j < source.length && /[0-9_]/.test(source[j])) j++;
      if (source[j] === '.') {
        j++;
        while (j < source.length && /[0-9_]/.test(source[j])) j++;
      }
      // An exponent only when digits follow, so "2e" is 2·e and "3pi" is 3·pi.
      if (/[eE]/.test(source[j] ?? '') && /^[eE][+-]?[0-9]/.test(source.slice(j, j + 3))) {
        j += source[j + 1] === '+' || source[j + 1] === '-' ? 2 : 1;
        while (j < source.length && /[0-9_]/.test(source[j])) j++;
      }
      if (source[j] === '.') throw usageError(`Invalid number '${source.slice(i, j + 1)}' at position ${pos}`);
      const text = source.slice(i, j);
      const value = Number(stripUnderscores(text, pos));
      if (Number.isNaN(value)) throw usageError(`Invalid number '${text}' at position ${pos}`);
      tokens.push({ kind: 'number', text, value, pos });
      i = j;
      continue;
    }

    if (isIdentStart(c)) {
      let j = i + 1;
      while (j < source.length && isIdentPart(source[j])) j++;
      tokens.push({ kind: 'ident', text: source.slice(i, j), pos });
      i = j;
      continue;
    }

    if (c === '(' || c === ')' || c === ',' || c === ';') {
      tokens.push({ kind: c, text: c, pos });
      i++;
      continue;
    }

    const op = OPERATORS.find((o) => source.startsWith(o, i));
    if (op) {
      tokens.push({ kind: 'op', text: op, pos });
      i += op.length;
      continue;
    }
    if (c === '=') {
      tokens.push({ kind: '=', text: c, pos });
      i++;
      continue;
    }

    // Unicode operators people paste from documents.
    const unicode: Record<string, string> = { '×': '*', '·': '*', '÷': '/', '−': '-', '≤': '<=', '≥': '>=', '≠': '!=' };
    if (unicode[c]) {
      tokens.push({ kind: 'op', text: unicode[c], pos });
      i++;
      continue;
    }

    // eslint-disable-next-line no-control-regex -- show control characters by code, never raw
    const shown = /[\x00-\x1f\x7f]/.test(c) ? `U+${c.charCodeAt(0).toString(16).toUpperCase().padStart(4, '0')}` : `'${c}'`;
    throw usageError(`Unexpected character ${shown} at position ${pos}`);
  }
  return tokens;
}

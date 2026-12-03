import { calcError, usageError } from '../core/errors.js';
import type { Context } from '../core/context.js';
import * as Z from '../core/integers.js';
import { parseExpression, type Node } from './parser.js';

const INTEGER_TEXT = /^(0[xX][0-9a-fA-F_]+|0[bB][01_]+|0[oO][0-7_]+|[0-9][0-9_]*)$/;

/**
 * Evaluates an expression exactly in integers (bigint), for arguments that must be exact integers:
 * `calc isprime 2^89-1`, `calc tohex 2^64`, `calc factor 10!+1`. Returns undefined when the expression
 * isn't a pure integer expression (it has a fraction, a constant such as pi, a non-integer function…), so
 * the caller can fall back to ordinary floating-point evaluation.
 */
export function evaluateExactInteger(source: string, ctx: Context): bigint | undefined {
  return exact(parseExpression(source), ctx);
}

export function exact(node: Node, ctx: Context): bigint | undefined {
  switch (node.type) {
    case 'number': {
      const text = node.text.replace(/_/g, '');
      if (INTEGER_TEXT.test(text)) return BigInt(/^0[xXbBoO]/.test(text) ? text.slice(0, 2).toLowerCase() + text.slice(2) : text);
      // 1e21, 2.5e3: decimal literals with an exponent that still denote integers.
      const sci = /^(\d*)\.?(\d*)[eE]\+?(\d+)$/.exec(text);
      if (sci && Number(sci[3]) >= sci[2].length && Number(sci[3]) <= 1000) {
        return BigInt(sci[1] + sci[2] || '0') * 10n ** BigInt(Number(sci[3]) - sci[2].length);
      }
      return Number.isSafeInteger(node.value) ? BigInt(node.value) : undefined;
    }
    case 'name': {
      const v = ctx.vars.get(node.name);
      if (typeof v === 'bigint') return v;
      return v !== undefined && Number.isSafeInteger(v) ? BigInt(v) : undefined;
    }
    case 'unary': {
      const a = exact(node.arg, ctx);
      if (a === undefined) return undefined;
      if (node.op === '-') return -a;
      if (node.op === '+') return a;
      if (node.op === '~') return ~a;
      return undefined;
    }
    case 'postfix': {
      const a = exact(node.arg, ctx);
      if (a === undefined) return undefined;
      if (a < 0n) throw usageError('factorial is defined for non-negative integers');
      return Z.factorial(Number(a));
    }
    case 'binary': {
      // Comparisons and logic aren't integer arithmetic (and && / || must short-circuit): leave them to the
      // ordinary evaluator before evaluating either side.
      if (!['+', '-', '*', '/', '%', '^', '&', '|', '<<', '>>'].includes(node.op)) return undefined;
      const a = exact(node.left, ctx);
      const b = a === undefined ? undefined : exact(node.right, ctx);
      if (a === undefined || b === undefined) return undefined;
      switch (node.op) {
        case '+':
          return a + b;
        case '-':
          return a - b;
        case '*':
          return a * b;
        case '/':
          if (b === 0n) throw calcError('Division by zero');
          return a % b === 0n ? a / b : undefined;
        case '%':
          if (b === 0n) throw calcError('Modulo by zero');
          return a % b;
        case '^':
          return b < 0n ? undefined : Z.pow(a, b);
        case '&':
          return a & b;
        case '|':
          return a | b;
        case '<<':
        case '>>':
          if (b < 0n || b > 1_000_000n) throw usageError('The shift amount must be between 0 and 1,000,000');
          return node.op === '<<' ? a << b : a >> b;
      }
      return undefined;
    }
    case 'call': {
      const args = node.args.map((arg) => exact(arg, ctx));
      if (args.some((a) => a === undefined)) return undefined;
      const xs = args as bigint[];
      switch (node.name) {
        case 'abs':
          return xs.length === 1 ? Z.abs(xs[0]) : undefined;
        case 'gcd':
          return xs.length ? xs.reduce(Z.gcd) : undefined;
        case 'lcm':
          return xs.length ? xs.reduce(Z.lcm) : undefined;
        case 'mod':
          return xs.length === 2 ? (xs[1] === 0n ? undefined : Z.mod(xs[0], xs[1])) : undefined;
        case 'pow':
          return xs.length === 2 && xs[1] >= 0n ? Z.pow(xs[0], xs[1]) : undefined;
        case 'xor':
          return xs.length === 2 ? xs[0] ^ xs[1] : undefined;
        case 'min':
          return xs.length ? xs.reduce((m, x) => (x < m ? x : m)) : undefined;
        case 'max':
          return xs.length ? xs.reduce((m, x) => (x > m ? x : m)) : undefined;
        case 'factorial':
        case 'fact':
          return xs.length === 1 && xs[0] >= 0n ? Z.factorial(Number(xs[0])) : undefined;
      }
      return undefined;
    }
  }
}

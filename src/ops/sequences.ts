import { calcError, limitError, Limits, usageError } from '../core/errors.js';
import * as Z from '../core/integers.js';
import { count, int, num, optional, text } from './params.js';
import type { Operation } from './types.js';

const SEQUENCE = { name: 'sequence', summary: 'List every term instead of only the last one' };

const checkLength = (n: number): void => {
  if (n > Limits.listLength) throw limitError(`The list is limited to ${Limits.listLength.toLocaleString('en-US')} terms`);
};

const positiveTerm = (n: number): number => {
  if (n < 1) throw usageError('n counts terms from 1, so it must be at least 1');
  return n;
};

/** ζ(s) for real s > 1 by Euler–Maclaurin summation: full double precision with ~20 terms. */
function zeta(s: number, terms?: number): number {
  if (!(s > 1)) throw calcError('This zeta implementation converges only for s > 1');
  const N = terms ?? 20;
  if (N < 1) throw usageError('terms must be at least 1');
  if (N > Limits.iterations) throw limitError(`terms is limited to ${Limits.iterations.toLocaleString('en-US')}`);
  let sum = 0;
  for (let k = N - 1; k >= 1; k--) sum += Math.pow(k, -s);
  if (terms !== undefined && terms > 1000) {
    // Plain partial sum plus the integral tail when the user asks for many terms.
    return sum + Math.pow(N, -s) + Math.pow(N, 1 - s) / (s - 1) - Math.pow(N, -s) / 2;
  }
  // Tail: N^(1−s)/(s−1) + N^−s/2 + Σ B₂ⱼ/(2j)! · s(s+1)…(s+2j−2) · N^(−s−2j+1)
  const B = [1 / 6, -1 / 30, 1 / 42, -1 / 30, 5 / 66, -691 / 2730, 7 / 6];
  let tail = Math.pow(N, 1 - s) / (s - 1) + Math.pow(N, -s) / 2;
  let rising = s; // s(s+1)…(s+2j−2)
  let fact = 2; // (2j)!
  for (let j = 1; j <= B.length; j++) {
    tail += (B[j - 1] / fact) * rising * Math.pow(N, -s - 2 * j + 1);
    rising *= (s + 2 * j - 1) * (s + 2 * j);
    fact *= (2 * j + 1) * (2 * j + 2);
  }
  return sum + tail;
}

const EULER_GAMMA = 0.5772156649015329;

function harmonic(n: number): number {
  if (n <= 1e6) {
    let s = 0;
    for (let k = n; k >= 1; k--) s += 1 / k; // smallest terms first for accuracy
    return s;
  }
  // Asymptotic expansion: exact to double precision for large n.
  return Math.log(n) + EULER_GAMMA + 1 / (2 * n) - 1 / (12 * n * n) + 1 / (120 * n ** 4);
}

function taylor(fn: string, x: number, terms: number): number {
  if (terms < 1) throw usageError('Use at least 1 term');
  if (terms > 10_000) throw limitError('terms is limited to 10,000');
  let sum = 0;
  switch (fn) {
    case 'exp': {
      let term = 1;
      for (let k = 0; k < terms; k++) {
        sum += term;
        term *= x / (k + 1);
      }
      return sum;
    }
    case 'sin':
    case 'cos': {
      let term = fn === 'sin' ? x : 1;
      let k = fn === 'sin' ? 1 : 0;
      for (let i = 0; i < terms; i++, k += 2) {
        sum += term;
        term *= (-x * x) / ((k + 1) * (k + 2));
      }
      return sum;
    }
    case 'ln': {
      // ln(1 + x) = x − x²/2 + x³/3 − …, converges for −1 < x ≤ 1
      if (x <= -1 || x > 1) throw calcError('The series for ln(1 + x) converges only for −1 < x ≤ 1');
      let power = x;
      for (let k = 1; k <= terms; k++, power *= x) sum += ((k % 2 ? 1 : -1) * power) / k;
      return sum;
    }
  }
  throw usageError(`Unknown function '${fn}'; choose exp, sin, cos or ln`);
}

export const sequences: Operation[] = [
  {
    name: 'fibonacci',
    aliases: ['fib'],
    category: 'Sequences & series',
    summary: 'The nth Fibonacci number F(n), exactly; --sequence lists F(0) … F(n)',
    params: [count('n')],
    flags: [SEQUENCE],
    stdin: 'each',
    examples: [
      ['calc fibonacci 10', '55'],
      ['calc fib --sequence 10', '0, 1, 1, 2, 3, 5, 8, 13, 21, 34, 55'],
      ['calc fib 100', '354224848179261915075'],
    ],
    run: ({ args: [n], flags }) => {
      const k = n as number;
      if (!flags.has('sequence')) return Z.fibonacci(k);
      checkLength(k + 1);
      const out: bigint[] = [];
      let [a, b] = [0n, 1n];
      for (let i = 0; i <= k; i++) {
        out.push(a);
        [a, b] = [b, a + b];
        if (i % 1000 === 0 && a.toString(16).length * 1.2 > Limits.integerDigits) throw limitError('The terms grow too large');
      }
      return out;
    },
  },
  {
    name: 'fibonaccisum',
    aliases: ['fibsum'],
    category: 'Sequences & series',
    summary: 'F(0) + F(1) + … + F(n) = F(n+2) − 1',
    params: [count('n')],
    stdin: 'each',
    examples: [['calc fibonaccisum 10', '143']],
    run: ({ args: [n] }) => Z.fibonacci((n as number) + 2) - 1n,
  },
  {
    name: 'arithmetic',
    category: 'Sequences & series',
    summary: 'The nth term of an arithmetic sequence (first, first+d, …); --sequence lists n terms',
    params: [num('first'), num('difference'), count('n')],
    flags: [SEQUENCE],
    stdin: 'none',
    examples: [
      ['calc arithmetic 5 3 10', '32'],
      ['calc arithmetic --sequence 5 3 5', '5, 8, 11, 14, 17'],
    ],
    run: ({ args: [a, d, n], flags }) => {
      const k = positiveTerm(n as number);
      const term = (i: number): number => (a as number) + i * (d as number);
      if (!flags.has('sequence')) return term(k - 1);
      checkLength(k);
      return Array.from({ length: k }, (_, i) => term(i));
    },
  },
  {
    name: 'geometric',
    category: 'Sequences & series',
    summary: 'The nth term of a geometric sequence (first, first·r, …); --sequence lists n terms',
    params: [num('first'), num('ratio'), count('n')],
    flags: [SEQUENCE],
    stdin: 'none',
    examples: [
      ['calc geometric 2 3 5', '162'],
      ['calc geometric --sequence 1 -2 5', '1, -2, 4, -8, 16'],
    ],
    run: ({ args: [a, r, n], flags }) => {
      const k = positiveTerm(n as number);
      const term = (i: number): number => (a as number) * Math.pow(r as number, i);
      if (!flags.has('sequence')) return term(k - 1);
      checkLength(k);
      return Array.from({ length: k }, (_, i) => term(i));
    },
  },
  {
    name: 'sumarithmetic',
    category: 'Sequences & series',
    summary: 'Sum of the first n terms of an arithmetic sequence',
    params: [num('first'), num('difference'), count('n')],
    stdin: 'none',
    examples: [['calc sumarithmetic 1 1 100', '5050']],
    run: ({ args: [a, d, n] }) => ((n as number) / 2) * (2 * (a as number) + ((n as number) - 1) * (d as number)),
  },
  {
    name: 'sumgeometric',
    category: 'Sequences & series',
    summary: 'Sum of the first n terms of a geometric sequence',
    params: [num('first'), num('ratio'), count('n')],
    stdin: 'none',
    examples: [['calc sumgeometric 1 2 10', '1023']],
    run: ({ args: [a, r, n] }) =>
      (r as number) === 1
        ? (a as number) * (n as number)
        : ((a as number) * (Math.pow(r as number, n as number) - 1)) / ((r as number) - 1),
  },
  {
    name: 'triangular',
    category: 'Sequences & series',
    summary: 'The nth triangular number: 1 + 2 + … + n',
    params: [int('n')],
    stdin: 'each',
    examples: [['calc triangular 100', '5050']],
    run: ({ args: [n] }) => {
      const k = n as bigint;
      if (k < 0n) throw usageError('n must not be negative');
      return (k * (k + 1n)) / 2n;
    },
  },
  {
    name: 'series',
    category: 'Sequences & series',
    summary: 'Sum of a series: arithmetic <start> <step> <end>, geometric <first> <ratio> <count>, squares|cubes <from> <to>',
    params: [text('type', { choices: ['arithmetic', 'geometric', 'squares', 'power', 'cubes'] }), num('a'), num('b'), optional(num('c'))],
    stdin: 'none',
    examples: [
      ['calc series arithmetic 1 1 100', '5050'],
      ['calc series squares 1 10', '385'],
    ],
    run: ({ args: [type, a0, b0, c0] }) => {
      const [a, b, c] = [a0 as number, b0 as number, c0 as number | undefined];
      if (type === 'arithmetic' || type === 'geometric') {
        if (c === undefined) throw usageError(`series ${type} needs three numbers`);
        if (type === 'geometric') {
          if (!Number.isInteger(c) || c < 0) throw usageError('The count must be a non-negative integer');
          return b === 1 ? a * c : (a * (Math.pow(b, c) - 1)) / (b - 1);
        }
        if (b === 0) throw usageError('The step cannot be zero');
        if ((c - a) / b < 0) return 0;
        const terms = Math.floor((c - a) / b + 1e-9) + 1;
        return (terms / 2) * (2 * a + (terms - 1) * b);
      }
      if (c !== undefined) throw usageError(`series ${type} takes two numbers: from and to`);
      if (!Number.isInteger(a) || !Number.isInteger(b)) throw usageError('from and to must be integers');
      if (a > b) return 0;
      // P(n) − P(n−1) = n² (or n³) holds for every integer n, so Σ from a to b is P(b) − P(a−1).
      const P = type === 'cubes' ? (n: number): number => ((n * (n + 1)) / 2) ** 2 : (n: number): number => (n * (n + 1) * (2 * n + 1)) / 6;
      return P(b) - P(a - 1);
    },
  },
  {
    name: 'taylor',
    category: 'Sequences & series',
    summary: 'Approximate exp, sin, cos or ln(1+x) at x with a number of Taylor-series terms',
    params: [text('function', { choices: ['exp', 'sin', 'cos', 'ln'] }), num('x'), count('terms')],
    stdin: 'none',
    examples: [
      ['calc taylor exp 1 10', '2.71828152557319'],
      ['calc taylor sin 0.5 3', '0.479427083333333'],
    ],
    run: ({ args: [fn, x, terms] }) => taylor(fn as string, x as number, terms as number),
  },
  {
    name: 'harmonic',
    category: 'Sequences & series',
    summary: 'The nth harmonic number: 1 + 1/2 + … + 1/n',
    params: [count('n')],
    stdin: 'each',
    examples: [['calc harmonic 10', '2.92896825396825']],
    run: ({ args: [n] }) => harmonic(n as number),
  },
  {
    name: 'zeta',
    aliases: ['riemann'],
    category: 'Sequences & series',
    summary: 'Riemann zeta function ζ(s) for real s > 1',
    details:
      'Computed by Euler–Maclaurin summation to full double precision. An optional number of terms gives a plain partial sum with a tail correction.',
    params: [num('s'), optional(count('terms'))],
    stdin: 'each',
    examples: [
      ['calc zeta 2', '1.64493406684823'],
      ['calc zeta 3', '1.20205690315959'],
    ],
    run: ({ args: [s, terms] }) => zeta(s as number, terms as number | undefined),
  },
];

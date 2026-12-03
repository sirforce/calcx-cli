import { calcError, usageError } from '../core/errors.js';
import { fromRadians, trig, type Context } from '../core/context.js';
import * as int from '../core/integers.js';

export type Scalar = number | boolean;

export interface FunctionDef {
  readonly name: string;
  readonly signature: string;
  readonly summary: string;
  readonly min: number;
  readonly max: number;
  readonly fn: (args: number[], ctx: Context) => Scalar;
}

export const CONSTANTS: Readonly<Record<string, number>> = {
  pi: Math.PI,
  π: Math.PI,
  tau: 2 * Math.PI,
  τ: 2 * Math.PI,
  e: Math.E,
  phi: (1 + Math.sqrt(5)) / 2,
  φ: (1 + Math.sqrt(5)) / 2,
};

export const CONSTANT_DOCS: ReadonlyArray<readonly [string, string]> = [
  ['pi, π', 'π = 3.14159…'],
  ['tau, τ', '2π = 6.28318…'],
  ['e', "Euler's number = 2.71828…"],
  ['phi, φ', 'The golden ratio = 1.61803…'],
  ['ans', 'The previous result (interactive mode and multi-line input)'],
];

/** Requires a safe integer, for functions that are only defined on integers. */
export function requireInteger(x: number, fn: string, what = 'argument'): number {
  if (!Number.isInteger(x)) throw usageError(`${fn}: the ${what} must be an integer, got ${x}`);
  if (!Number.isSafeInteger(x)) throw usageError(`${fn}: the ${what} is too large to be exact (max 2^53 − 1)`);
  return x;
}

const domain = (ok: boolean, message: string): void => {
  if (!ok) throw calcError(message);
};

const toNumberExact = (n: bigint, fn: string): number => {
  const x = Number(n);
  if (!Number.isFinite(x)) throw calcError(`${fn}: the result is too large for an expression; use 'calc ${fn}' for the exact value`);
  return x;
};

const bitwise = (a: number, b: number, fn: string, op: (x: bigint, y: bigint) => bigint): number => {
  const r = op(BigInt(requireInteger(a, fn)), BigInt(requireInteger(b, fn)));
  return Number(r);
};

const defs: FunctionDef[] = [
  // Basic
  { name: 'abs', signature: 'abs(x)', summary: 'Absolute value', min: 1, max: 1, fn: ([x]) => Math.abs(x) },
  { name: 'sign', signature: 'sign(x)', summary: '−1, 0 or 1', min: 1, max: 1, fn: ([x]) => Math.sign(x) },
  {
    name: 'sqrt',
    signature: 'sqrt(x)',
    summary: 'Square root',
    min: 1,
    max: 1,
    fn: ([x]) => (domain(x >= 0, `sqrt is not defined for negative numbers (${x})`), Math.sqrt(x)),
  },
  { name: 'cbrt', signature: 'cbrt(x)', summary: 'Cube root', min: 1, max: 1, fn: ([x]) => Math.cbrt(x) },
  {
    name: 'root',
    signature: 'root(x, n)',
    summary: 'nth root (odd roots of negatives are allowed)',
    min: 2,
    max: 2,
    fn: ([x, n]) => {
      domain(n !== 0, 'root: n cannot be zero');
      if (x < 0) {
        domain(Number.isInteger(n) && Math.abs(n) % 2 === 1, `root: an even root of a negative number (${x}) is not real`);
        return -Math.pow(-x, 1 / n);
      }
      return Math.pow(x, 1 / n);
    },
  },
  { name: 'pow', signature: 'pow(x, y)', summary: 'x to the power y', min: 2, max: 2, fn: ([x, y]) => Math.pow(x, y) },
  { name: 'exp', signature: 'exp(x)', summary: 'e to the power x', min: 1, max: 1, fn: ([x]) => Math.exp(x) },
  {
    name: 'ln',
    signature: 'ln(x)',
    summary: 'Natural logarithm',
    min: 1,
    max: 1,
    fn: ([x]) => (domain(x > 0, `ln is defined for positive numbers only (${x})`), Math.log(x)),
  },
  {
    name: 'log',
    signature: 'log(x[, base])',
    summary: 'Natural logarithm, or logarithm to a base',
    min: 1,
    max: 2,
    fn: ([x, b]) => {
      domain(x > 0, `log is defined for positive numbers only (${x})`);
      if (b === undefined) return Math.log(x);
      domain(b > 0 && b !== 1, `log: the base must be positive and not 1 (${b})`);
      return Math.log(x) / Math.log(b);
    },
  },
  {
    name: 'log2',
    signature: 'log2(x)',
    summary: 'Base-2 logarithm',
    min: 1,
    max: 1,
    fn: ([x]) => (domain(x > 0, `log2 is defined for positive numbers only (${x})`), Math.log2(x)),
  },
  {
    name: 'log10',
    signature: 'log10(x)',
    summary: 'Base-10 logarithm',
    min: 1,
    max: 1,
    fn: ([x]) => (domain(x > 0, `log10 is defined for positive numbers only (${x})`), Math.log10(x)),
  },
  {
    name: 'hypot',
    signature: 'hypot(x, y, …)',
    summary: 'Square root of the sum of squares',
    min: 1,
    max: Infinity,
    fn: (a) => Math.hypot(...a),
  },

  // Trigonometry (radians unless --degrees)
  { name: 'sin', signature: 'sin(x)', summary: 'Sine', min: 1, max: 1, fn: ([x], c) => trig('sin', x, c) },
  { name: 'cos', signature: 'cos(x)', summary: 'Cosine', min: 1, max: 1, fn: ([x], c) => trig('cos', x, c) },
  { name: 'tan', signature: 'tan(x)', summary: 'Tangent', min: 1, max: 1, fn: ([x], c) => trig('tan', x, c) },
  {
    name: 'asin',
    signature: 'asin(x)',
    summary: 'Inverse sine',
    min: 1,
    max: 1,
    fn: ([x], c) => (domain(x >= -1 && x <= 1, `asin is defined for −1 ≤ x ≤ 1 (${x})`), fromRadians(Math.asin(x), c)),
  },
  {
    name: 'acos',
    signature: 'acos(x)',
    summary: 'Inverse cosine',
    min: 1,
    max: 1,
    fn: ([x], c) => (domain(x >= -1 && x <= 1, `acos is defined for −1 ≤ x ≤ 1 (${x})`), fromRadians(Math.acos(x), c)),
  },
  { name: 'atan', signature: 'atan(x)', summary: 'Inverse tangent', min: 1, max: 1, fn: ([x], c) => fromRadians(Math.atan(x), c) },
  {
    name: 'atan2',
    signature: 'atan2(y, x)',
    summary: 'Angle of the point (x, y)',
    min: 2,
    max: 2,
    fn: ([y, x], c) => fromRadians(Math.atan2(y, x), c),
  },
  { name: 'sinh', signature: 'sinh(x)', summary: 'Hyperbolic sine', min: 1, max: 1, fn: ([x]) => Math.sinh(x) },
  { name: 'cosh', signature: 'cosh(x)', summary: 'Hyperbolic cosine', min: 1, max: 1, fn: ([x]) => Math.cosh(x) },
  { name: 'tanh', signature: 'tanh(x)', summary: 'Hyperbolic tangent', min: 1, max: 1, fn: ([x]) => Math.tanh(x) },
  { name: 'asinh', signature: 'asinh(x)', summary: 'Inverse hyperbolic sine', min: 1, max: 1, fn: ([x]) => Math.asinh(x) },
  {
    name: 'acosh',
    signature: 'acosh(x)',
    summary: 'Inverse hyperbolic cosine',
    min: 1,
    max: 1,
    fn: ([x]) => (domain(x >= 1, `acosh is defined for x ≥ 1 (${x})`), Math.acosh(x)),
  },
  {
    name: 'atanh',
    signature: 'atanh(x)',
    summary: 'Inverse hyperbolic tangent',
    min: 1,
    max: 1,
    fn: ([x]) => (domain(x > -1 && x < 1, `atanh is defined for −1 < x < 1 (${x})`), Math.atanh(x)),
  },
  { name: 'deg', signature: 'deg(x)', summary: 'Radians to degrees', min: 1, max: 1, fn: ([x]) => (x * 180) / Math.PI },
  { name: 'rad', signature: 'rad(x)', summary: 'Degrees to radians', min: 1, max: 1, fn: ([x]) => (x * Math.PI) / 180 },

  // Rounding
  { name: 'floor', signature: 'floor(x)', summary: 'Round down', min: 1, max: 1, fn: ([x]) => Math.floor(x) },
  { name: 'ceil', signature: 'ceil(x)', summary: 'Round up', min: 1, max: 1, fn: ([x]) => Math.ceil(x) },
  { name: 'trunc', signature: 'trunc(x)', summary: 'Round toward zero', min: 1, max: 1, fn: ([x]) => Math.trunc(x) },
  {
    name: 'round',
    signature: 'round(x[, digits])',
    summary: 'Round half away from zero, optionally to decimal places',
    min: 1,
    max: 2,
    fn: ([x, d]) => roundTo(x, d === undefined ? 0 : requireInteger(d, 'round', 'number of digits')),
  },
  {
    name: 'clamp',
    signature: 'clamp(x, lo, hi)',
    summary: 'Limit x to the range [lo, hi]',
    min: 3,
    max: 3,
    fn: ([x, lo, hi]) => (domain(lo <= hi, `clamp: lo (${lo}) is greater than hi (${hi})`), Math.min(Math.max(x, lo), hi)),
  },

  // Aggregates
  { name: 'min', signature: 'min(a, b, …)', summary: 'Smallest argument', min: 1, max: Infinity, fn: (a) => Math.min(...a) },
  { name: 'max', signature: 'max(a, b, …)', summary: 'Largest argument', min: 1, max: Infinity, fn: (a) => Math.max(...a) },
  {
    name: 'sum',
    signature: 'sum(a, b, …)',
    summary: 'Sum of the arguments',
    min: 1,
    max: Infinity,
    fn: (a) => a.reduce((s, x) => s + x, 0),
  },
  {
    name: 'mean',
    signature: 'mean(a, b, …)',
    summary: 'Arithmetic mean (also avg)',
    min: 1,
    max: Infinity,
    fn: (a) => a.reduce((s, x) => s + x, 0) / a.length,
  },
  {
    name: 'avg',
    signature: 'avg(a, b, …)',
    summary: 'Arithmetic mean (also mean)',
    min: 1,
    max: Infinity,
    fn: (a) => a.reduce((s, x) => s + x, 0) / a.length,
  },

  // Integers
  {
    name: 'mod',
    signature: 'mod(a, m)',
    summary: 'Euclidean remainder (never negative); a % m keeps the sign of a',
    min: 2,
    max: 2,
    fn: ([a, m]) => {
      domain(m !== 0, 'mod: the modulus cannot be zero');
      const r = a % m;
      return r < 0 ? r + Math.abs(m) : r;
    },
  },
  {
    name: 'gcd',
    signature: 'gcd(a, b, …)',
    summary: 'Greatest common divisor',
    min: 1,
    max: Infinity,
    fn: (a) => Number(a.map((x) => BigInt(requireInteger(x, 'gcd'))).reduce((g, x) => int.gcd(g, x))),
  },
  {
    name: 'lcm',
    signature: 'lcm(a, b, …)',
    summary: 'Least common multiple',
    min: 1,
    max: Infinity,
    fn: (a) =>
      toNumberExact(
        a.map((x) => BigInt(requireInteger(x, 'lcm'))).reduce((l, x) => int.lcm(l, x)),
        'lcm',
      ),
  },
  {
    name: 'factorial',
    signature: 'factorial(n), n!',
    summary: 'Factorial',
    min: 1,
    max: 1,
    fn: ([n]) => factorialNumber(n),
  },
  {
    name: 'ncr',
    signature: 'ncr(n, k)',
    summary: 'Combinations: n choose k',
    min: 2,
    max: 2,
    fn: ([n, k]) => toNumberExact(int.binomial(nonNegative(n, 'ncr', 'n'), nonNegative(k, 'ncr', 'k')), 'combine'),
  },
  {
    name: 'npr',
    signature: 'npr(n, k)',
    summary: 'Permutations of k items from n',
    min: 2,
    max: 2,
    fn: ([n, k]) => toNumberExact(int.permutations(nonNegative(n, 'npr', 'n'), nonNegative(k, 'npr', 'k')), 'permute'),
  },
  {
    name: 'isprime',
    signature: 'isprime(n)',
    summary: 'true if n is prime',
    min: 1,
    max: 1,
    fn: ([n]) => int.isPrime(BigInt(requireInteger(n, 'isprime'))),
  },
  {
    name: 'xor',
    signature: 'xor(a, b)',
    summary: 'Bitwise exclusive or (^ is power)',
    min: 2,
    max: 2,
    fn: ([a, b]) => bitwise(a, b, 'xor', (x, y) => x ^ y),
  },
];

function nonNegative(x: number, fn: string, what: string): number {
  requireInteger(x, fn, what);
  if (x < 0) throw usageError(`${fn}: ${what} must not be negative (${x})`);
  return x;
}

export function factorialNumber(n: number): number {
  nonNegative(n, 'factorial', 'n');
  if (n > 170) throw calcError(`${n}! is too large for an expression; 'calc factorial ${n}' prints it exactly`);
  return Number(int.factorial(n));
}

/** Rounds half away from zero to `digits` decimal places, avoiding the 1.005 → 1.00 binary-float trap. */
export function roundTo(x: number, digits: number): number {
  if (digits < -308 || digits > 100) throw usageError('round: digits must be between −308 and 100');
  if (!Number.isFinite(x)) return x;
  // Shift the decimal point in the decimal string rather than multiplying, so 1.005 stays 1.005.
  const shift = (v: number, by: number): number => {
    const [mantissa, exponent = '0'] = String(v).split('e');
    return Number(`${mantissa}e${Number(exponent) + by}`);
  };
  const sign = x < 0 ? -1 : 1;
  // Math.round rounds .5 up; on |x| that is "away from zero".
  return sign * shift(Math.round(shift(Math.abs(x), digits)), -digits);
}

export { bitwise };

const byName = new Map<string, FunctionDef>(defs.map((d) => [d.name, d]));
byName.set('fact', byName.get('factorial')!);
byName.set('comb', byName.get('ncr')!);
byName.set('perm', byName.get('npr')!);

export const FUNCTIONS: readonly FunctionDef[] = defs;

export const isFunctionName = (name: string): boolean => byName.has(name);
export const getFunction = (name: string): FunctionDef | undefined => byName.get(name);
export const functionNames = (): string[] => [...byName.keys()];

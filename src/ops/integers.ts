import { calcError, limitError, Limits, usageError } from '../core/errors.js';
import * as Z from '../core/integers.js';
import { count, int, ints, text } from './params.js';
import type { Operation } from './types.js';

const big = (v: unknown): bigint => v as bigint;
const positive = (n: bigint, what = 'n'): bigint => {
  if (n < 1n) throw usageError(`${what} must be a positive integer, got ${n}`);
  return n;
};

// ---------------------------------------------------------------- number theory

function primesUpTo(limit: number): bigint[] {
  if (limit > Limits.sieve) {
    throw limitError(`primes is limited to ${Limits.sieve.toLocaleString('en-US')}; use --count for the first n primes`);
  }
  const composite = new Uint8Array(limit + 1);
  const out: bigint[] = [];
  for (let i = 2; i <= limit; i++) {
    if (composite[i]) continue;
    out.push(BigInt(i));
    if (out.length > Limits.listLength) {
      throw limitError(`The list would have more than ${Limits.listLength.toLocaleString('en-US')} items`);
    }
    for (let j = i * i; j <= limit; j += i) composite[j] = 1;
  }
  return out;
}

function firstPrimes(n: number): bigint[] {
  if (n > Limits.listLength) throw limitError(`The list is limited to ${Limits.listLength.toLocaleString('en-US')} items`);
  if (n === 0) return [];
  // The nth prime is below n(ln n + ln ln n) for n ≥ 6.
  const bound = n < 6 ? 13 : Math.ceil(n * (Math.log(n) + Math.log(Math.log(n))));
  return primesUpTo(bound).slice(0, n);
}

function divisors(n: bigint): bigint[] {
  const factors = Z.factorize(positive(n));
  let divs = [1n];
  const counts = new Map<bigint, number>();
  for (const p of factors) counts.set(p, (counts.get(p) ?? 0) + 1);
  for (const [p, k] of counts) {
    const next: bigint[] = [];
    for (const d of divs) {
      let pk = 1n;
      for (let i = 0; i <= k; i++, pk *= p) next.push(d * pk);
    }
    divs = next;
    if (divs.length > Limits.listLength) throw limitError('The number has too many divisors to list');
  }
  return divs.sort((a, b) => (a < b ? -1 : a > b ? 1 : 0));
}

export const numberTheory: Operation[] = [
  {
    name: 'isprime',
    category: 'Number theory',
    summary: 'true if n is prime (exact below 3.3 × 10^24, any size accepted)',
    params: [int('n')],
    stdin: 'each',
    predicate: true,
    examples: [
      ['calc isprime 97', 'true'],
      ['calc isprime 2^31-1', 'true'],
      ['calc isprime 18446744073709551557', 'true'],
    ],
    run: ({ args: [n] }) => Z.isPrime(big(n)),
  },
  {
    name: 'primefactors',
    aliases: ['factor', 'factors'],
    category: 'Number theory',
    summary: 'Prime factorisation, with repeats, in ascending order',
    params: [int('n')],
    stdin: 'each',
    examples: [
      ['calc factor 360', '2, 2, 2, 3, 3, 5'],
      ['calc factor 600851475143', '71, 839, 1471, 6857'],
    ],
    run: ({ args: [n] }) => (big(n) === 1n ? [] : Z.factorize(positive(big(n)))),
  },
  {
    name: 'divisors',
    category: 'Number theory',
    summary: 'All positive divisors of n, in ascending order',
    params: [int('n')],
    stdin: 'each',
    examples: [['calc divisors 28', '1, 2, 4, 7, 14, 28']],
    run: ({ args: [n] }) => divisors(big(n)),
  },
  {
    name: 'nextprime',
    category: 'Number theory',
    summary: 'Smallest prime greater than n',
    params: [int('n')],
    stdin: 'each',
    examples: [['calc nextprime 100', '101']],
    run: ({ args: [n] }) => Z.nextPrime(big(n)),
  },
  {
    name: 'prevprime',
    category: 'Number theory',
    summary: 'Largest prime less than n',
    params: [int('n')],
    stdin: 'each',
    examples: [['calc prevprime 100', '97']],
    run: ({ args: [n] }) => Z.prevPrime(big(n)),
  },
  {
    name: 'primes',
    category: 'Number theory',
    summary: 'Primes up to a limit, or the first n primes with --count',
    params: [count('n')],
    flags: [{ name: 'count', summary: 'List the first n primes instead of the primes up to n' }],
    stdin: 'none',
    examples: [
      ['calc primes 20', '2, 3, 5, 7, 11, 13, 17, 19'],
      ['calc primes --count 5', '2, 3, 5, 7, 11'],
    ],
    run: ({ args: [n], flags }) => (flags.has('count') ? firstPrimes(n as number) : primesUpTo(n as number)),
  },
  {
    name: 'totient',
    category: 'Number theory',
    summary: "Euler's totient φ(n): how many integers in 1..n are coprime to n",
    params: [int('n')],
    stdin: 'each',
    examples: [['calc totient 36', '12']],
    run: ({ args: [n] }) => Z.totient(big(n)),
  },
  {
    name: 'gcd',
    aliases: ['hcf'],
    category: 'Number theory',
    summary: 'Greatest common divisor',
    params: [ints('n')],
    stdin: 'list',
    examples: [['calc gcd 48 180 300', '12']],
    run: ({ args: [ns] }) => (ns as bigint[]).reduce((g, x) => Z.gcd(g, x)),
  },
  {
    name: 'lcm',
    category: 'Number theory',
    summary: 'Least common multiple',
    params: [ints('n')],
    stdin: 'list',
    examples: [['calc lcm 4 6 10', '60']],
    run: ({ args: [ns] }) => (ns as bigint[]).reduce((l, x) => Z.lcm(l, x)),
  },
  {
    name: 'modpow',
    category: 'Number theory',
    summary: 'base^exponent mod m, exactly, for integers of any size',
    params: [int('base'), int('exponent'), int('modulus')],
    stdin: 'none',
    examples: [
      ['calc modpow 4 13 497', '445'],
      ['calc modpow 2 -1 7', '4'],
    ],
    run: ({ args: [b, e, m] }) => Z.modPow(big(b), big(e), big(m)),
  },
  {
    name: 'modinv',
    category: 'Number theory',
    summary: 'Modular inverse: x with a·x ≡ 1 (mod m)',
    params: [int('a'), int('modulus')],
    stdin: 'none',
    examples: [['calc modinv 3 11', '4']],
    run: ({ args: [a, m] }) => Z.modInverse(big(a), big(m)),
  },
  {
    name: 'congruent',
    category: 'Number theory',
    summary: 'true if a ≡ b (mod m)',
    params: [int('a'), int('b'), int('modulus')],
    stdin: 'none',
    predicate: true,
    examples: [['calc congruent 38 14 12', 'true']],
    run: ({ args: [a, b, m] }) => {
      if (big(m) === 0n) throw calcError('The modulus cannot be zero');
      return Z.mod(big(a) - big(b), big(m)) === 0n;
    },
  },
  {
    name: 'crt',
    category: 'Number theory',
    summary: 'Chinese remainder theorem: the smallest x ≥ 0 with x ≡ aᵢ (mod mᵢ), given a₁ m₁ a₂ m₂ …',
    details: 'The moduli need not be coprime; calc reports an error if the congruences contradict each other.',
    params: [ints('a m', 4)],
    stdin: 'none',
    examples: [['calc crt 2 3 3 5 2 7', '23']],
    run: ({ args: [ns] }) => {
      const xs = ns as bigint[];
      if (xs.length % 2) throw usageError('crt takes pairs: a₁ m₁ a₂ m₂ …');
      const pairs: Array<[bigint, bigint]> = [];
      for (let i = 0; i < xs.length; i += 2) pairs.push([xs[i], xs[i + 1]]);
      return Z.chineseRemainder(pairs)[0];
    },
  },
];

// ---------------------------------------------------------------- combinatorics

const nk = (n: unknown, k: unknown): [number, number] => {
  if ((k as number) > (n as number)) throw usageError(`k (${k}) cannot be greater than n (${n})`);
  return [n as number, k as number];
};

export const combinatorics: Operation[] = [
  {
    name: 'factorial',
    aliases: ['fact'],
    category: 'Combinatorics',
    summary: 'n! exactly (up to n = 10,000)',
    params: [count('n')],
    stdin: 'each',
    examples: [
      ['calc factorial 20', '2432902008176640000'],
      ['calc factorial 25', '15511210043330985984000000'],
    ],
    run: ({ args: [n] }) => Z.factorial(n as number),
  },
  {
    name: 'combine',
    aliases: ['choose', 'ncr', 'binomial'],
    category: 'Combinatorics',
    summary: 'Combinations: ways to choose k of n items, order ignored (n choose k)',
    params: [count('n'), count('k')],
    stdin: 'none',
    examples: [['calc choose 52 5', '2598960']],
    run: ({ args: [n, k] }) => Z.binomial(...nk(n, k)),
  },
  {
    name: 'permute',
    aliases: ['npr', 'arrangements'],
    category: 'Combinatorics',
    summary: 'Permutations: ways to arrange k of n items, order matters',
    params: [count('n'), count('k')],
    stdin: 'none',
    examples: [['calc permute 10 3', '720']],
    run: ({ args: [n, k] }) => Z.permutations(...nk(n, k)),
  },
];

// ---------------------------------------------------------------- number bases

function toBase(n: bigint, base: number, upper = true): string {
  const s = Z.abs(n).toString(base);
  return (n < 0n ? '-' : '') + (upper ? s.toUpperCase() : s);
}

const BASE_PREFIX: Record<number, RegExp> = { 2: /^0b/i, 8: /^0o/i, 16: /^0x/i };
const DIGITS = '0123456789abcdefghijklmnopqrstuvwxyz';

function fromBase(textIn: string, base: number): bigint {
  let s = textIn.trim().replace(/_/g, '');
  const negative = s.startsWith('-');
  if (negative || s.startsWith('+')) s = s.slice(1);
  s = s.replace(BASE_PREFIX[base] ?? /^$/, '');
  const valid = DIGITS.slice(0, base);
  if (s === '' || [...s.toLowerCase()].some((c) => !valid.includes(c))) {
    const name = base === 2 ? 'binary' : base === 8 ? 'octal' : base === 16 ? 'hexadecimal' : `base-${base}`;
    throw usageError(
      `'${textIn}' is not a valid ${name} number (digits: ${valid.length <= 10 ? `0–${valid[valid.length - 1]}` : `0–9, a–${valid[valid.length - 1]}`})`,
    );
  }
  let n = 0n;
  const b = BigInt(base);
  for (const c of s.toLowerCase()) n = n * b + BigInt(valid.indexOf(c));
  return negative ? -n : n;
}

const checkBase = (b: number): number => {
  if (b < 2 || b > 36) throw usageError(`The base must be between 2 and 36, got ${b}`);
  return b;
};

export const bases: Operation[] = [
  {
    name: 'tobinary',
    aliases: ['tobin'],
    category: 'Number bases',
    summary: 'Integer to binary digits',
    params: [int('n')],
    stdin: 'each',
    examples: [['calc tobinary 10', '1010']],
    run: ({ args: [n] }) => toBase(big(n), 2),
  },
  {
    name: 'tooctal',
    aliases: ['tooct'],
    category: 'Number bases',
    summary: 'Integer to octal digits',
    params: [int('n')],
    stdin: 'each',
    examples: [['calc tooctal 64', '100']],
    run: ({ args: [n] }) => toBase(big(n), 8),
  },
  {
    name: 'tohex',
    category: 'Number bases',
    summary: 'Integer to hexadecimal digits (upper case)',
    params: [int('n')],
    stdin: 'each',
    examples: [
      ['calc tohex 255', 'FF'],
      ['calc tohex 2^32', '100000000'],
    ],
    run: ({ args: [n] }) => toBase(big(n), 16),
  },
  {
    name: 'frombinary',
    aliases: ['frombin'],
    category: 'Number bases',
    summary: 'Binary digits (optional 0b) to a decimal integer',
    params: [text('digits')],
    stdin: 'each',
    examples: [['calc frombinary 1010', '10']],
    run: ({ args: [s] }) => fromBase(s as string, 2),
  },
  {
    name: 'fromoctal',
    aliases: ['fromoct'],
    category: 'Number bases',
    summary: 'Octal digits (optional 0o) to a decimal integer',
    params: [text('digits')],
    stdin: 'each',
    examples: [['calc fromoctal 777', '511']],
    run: ({ args: [s] }) => fromBase(s as string, 8),
  },
  {
    name: 'fromhex',
    category: 'Number bases',
    summary: 'Hexadecimal digits (optional 0x) to a decimal integer',
    params: [text('digits')],
    stdin: 'each',
    examples: [
      ['calc fromhex FF', '255'],
      ['calc fromhex 0xDEADBEEF', '3735928559'],
    ],
    run: ({ args: [s] }) => fromBase(s as string, 16),
  },
  {
    name: 'tobase',
    category: 'Number bases',
    summary: 'Integer to digits in any base from 2 to 36 (lower case)',
    params: [int('n'), count('base')],
    stdin: 'none',
    examples: [
      ['calc tobase 255 36', '73'],
      ['calc tobase 1295 36', 'zz'],
    ],
    run: ({ args: [n, b] }) => toBase(big(n), checkBase(b as number), false),
  },
  {
    name: 'frombase',
    category: 'Number bases',
    summary: 'Digits in any base from 2 to 36 to a decimal integer',
    params: [text('digits'), count('base')],
    stdin: 'none',
    examples: [['calc frombase zz 36', '1295']],
    run: ({ args: [s, b] }) => fromBase(s as string, checkBase(b as number)),
  },
];

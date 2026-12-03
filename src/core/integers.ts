/**
 * Exact integer arithmetic on bigint: number theory and combinatorics. Every loop here is bounded by
 * Limits, so arbitrary input can't hang calc.
 */
import { calcError, limitError, Limits, usageError } from './errors.js';

export const abs = (n: bigint): bigint => (n < 0n ? -n : n);

export function gcd(a: bigint, b: bigint): bigint {
  a = abs(a);
  b = abs(b);
  while (b !== 0n) [a, b] = [b, a % b];
  return a;
}

export function lcm(a: bigint, b: bigint): bigint {
  if (a === 0n || b === 0n) return 0n;
  return abs((a / gcd(a, b)) * b);
}

/** Euclidean remainder: always in [0, |m|). */
export function mod(a: bigint, m: bigint): bigint {
  const r = a % m;
  return r < 0n ? r + abs(m) : r;
}

export function modPow(base: bigint, exponent: bigint, modulus: bigint): bigint {
  if (modulus === 0n) throw calcError('The modulus cannot be zero');
  if (exponent < 0n) {
    base = modInverse(base, modulus);
    exponent = -exponent;
  }
  const m = abs(modulus);
  if (m === 1n) return 0n;
  let result = 1n;
  base = mod(base, m);
  while (exponent > 0n) {
    if (exponent & 1n) result = (result * base) % m;
    exponent >>= 1n;
    base = (base * base) % m;
  }
  return result;
}

/** Returns [g, x, y] with a·x + b·y = g = gcd(a, b). Iterative, so huge inputs can't overflow the stack. */
export function extendedGcd(a: bigint, b: bigint): [bigint, bigint, bigint] {
  let [oldR, r] = [a, b];
  let [oldS, s] = [1n, 0n];
  let [oldT, t] = [0n, 1n];
  while (r !== 0n) {
    const q = oldR / r;
    [oldR, r] = [r, oldR - q * r];
    [oldS, s] = [s, oldS - q * s];
    [oldT, t] = [t, oldT - q * t];
  }
  return oldR < 0n ? [-oldR, -oldS, -oldT] : [oldR, oldS, oldT];
}

export function modInverse(a: bigint, m: bigint): bigint {
  if (m === 0n) throw calcError('The modulus cannot be zero');
  const am = abs(m);
  if (am === 1n) return 0n;
  const [g, x] = extendedGcd(mod(a, am), am);
  if (g !== 1n) throw calcError(`${a} has no inverse modulo ${m} (they share the factor ${g})`);
  return mod(x, am);
}

/** Solves x ≡ aᵢ (mod mᵢ). Moduli need not be coprime; returns [x, lcm] or throws if inconsistent. */
export function chineseRemainder(pairs: ReadonlyArray<readonly [bigint, bigint]>): [bigint, bigint] {
  let x = 0n;
  let m = 1n;
  for (const [a, mi0] of pairs) {
    if (mi0 === 0n) throw calcError('A modulus cannot be zero');
    const mi = abs(mi0);
    const [g, p] = extendedGcd(m, mi);
    const diff = mod(a, mi) - mod(x, mi);
    if (diff % g !== 0n) throw calcError('The congruences have no common solution');
    const l = (m / g) * mi;
    x = mod(x + m * mod((diff / g) * p, mi / g), l);
    m = l;
  }
  return [x, m];
}

// ---------------------------------------------------------------- primes

const SMALL_PRIMES: number[] = (() => {
  const sieve = new Uint8Array(10_000);
  const out: number[] = [];
  for (let i = 2; i < sieve.length; i++) {
    if (sieve[i]) continue;
    out.push(i);
    for (let j = i * i; j < sieve.length; j += i) sieve[j] = 1;
  }
  return out;
})();

/** Miller–Rabin bases that are deterministic for every n < 3.317 × 10^24. */
const MR_BASES = [2n, 3n, 5n, 7n, 11n, 13n, 17n, 19n, 23n, 29n, 31n, 37n, 41n];

/**
 * Primality test. Exact for n < 3.3 × 10^24 (deterministic Miller–Rabin); beyond that a strong
 * probable-prime test with 13 bases, whose error probability is far below 10^-24.
 */
export function isPrime(n: bigint): boolean {
  if (n < 2n) return false;
  for (const p of SMALL_PRIMES.slice(0, 25)) {
    const bp = BigInt(p);
    if (n === bp) return true;
    if (n % bp === 0n) return false;
  }
  let d = n - 1n;
  let s = 0;
  while ((d & 1n) === 0n) {
    d >>= 1n;
    s++;
  }
  outer: for (const a of MR_BASES) {
    let x = modPow(a, d, n);
    if (x === 1n || x === n - 1n) continue;
    for (let r = 1; r < s; r++) {
      x = (x * x) % n;
      if (x === n - 1n) continue outer;
    }
    return false;
  }
  return true;
}

/** Bits beyond which a prime search could take too long. */
const MAX_PRIME_SEARCH_BITS = 4096;

export function nextPrime(n: bigint): bigint {
  if (n < 2n) return 2n;
  if (n.toString(2).length > MAX_PRIME_SEARCH_BITS) throw limitError(`Numbers above 2^${MAX_PRIME_SEARCH_BITS} aren't supported`);
  let c = n + 1n;
  if (c !== 2n && (c & 1n) === 0n) c++;
  while (!isPrime(c)) c += 2n;
  return c;
}

export function prevPrime(n: bigint): bigint {
  if (n <= 2n) throw calcError(`There is no prime below ${n}`);
  if (n === 3n) return 2n;
  if (n.toString(2).length > MAX_PRIME_SEARCH_BITS) throw limitError(`Numbers above 2^${MAX_PRIME_SEARCH_BITS} aren't supported`);
  let c = n - 1n;
  if ((c & 1n) === 0n) c--;
  while (!isPrime(c)) c -= 2n;
  return c;
}

/**
 * Pollard–Brent iterations allowed for one whole factorisation: enough for any number whose second-largest
 * prime factor is below ~10^12, in about a second at worst.
 */
const RHO_BUDGET = 1_000_000;

function pollardBrent(n: bigint, c: bigint, budget: { left: number }): bigint | null {
  const f = (x: bigint): bigint => (x * x + c) % n;
  let y = 2n;
  let r = 1;
  let q = 1n;
  let g = 1n;
  let x: bigint;
  let ys = y;
  const m = 128;
  do {
    x = y;
    for (let i = 0; i < r; i++) y = f(y);
    let k = 0;
    while (k < r && g === 1n) {
      ys = y;
      const lim = Math.min(m, r - k);
      for (let i = 0; i < lim; i++) {
        y = f(y);
        q = (q * abs(x - y)) % n;
      }
      g = gcd(q, n);
      k += m;
      budget.left -= lim;
      if (budget.left <= 0) return null;
    }
    r *= 2;
  } while (g === 1n);
  if (g === n) {
    do {
      ys = f(ys);
      g = gcd(abs(x - ys), n);
    } while (g === 1n);
  }
  return g === n ? null : g;
}

/** Prime factorisation in ascending order, with multiplicity. */
export function factorize(n: bigint): bigint[] {
  if (n < 1n) throw usageError('Only positive integers can be factored');
  const factors: bigint[] = [];
  for (const p of SMALL_PRIMES) {
    const bp = BigInt(p);
    if (bp * bp > n) break;
    while (n % bp === 0n) {
      factors.push(bp);
      n /= bp;
    }
  }
  const stack = n > 1n ? [n] : [];
  const budget = { left: RHO_BUDGET };
  while (stack.length > 0) {
    const m = stack.pop()!;
    if (isPrime(m)) {
      factors.push(m);
      continue;
    }
    let d: bigint | null = null;
    for (let c = 1n; c < 20n && d === null && budget.left > 0; c++) d = pollardBrent(m, c, budget);
    if (d === null) {
      throw limitError(`Couldn't factor ${m} in reasonable time (it has two or more very large prime factors)`);
    }
    stack.push(d, m / d);
  }
  return factors.sort((a, b) => (a < b ? -1 : a > b ? 1 : 0));
}

export function totient(n: bigint): bigint {
  if (n < 1n) throw usageError('The totient is defined for positive integers');
  let result = n;
  for (const p of new Set(factorize(n))) result = (result / p) * (p - 1n);
  return result;
}

// ---------------------------------------------------------------- combinatorics

const checkDigits = (n: bigint, what: string): bigint => {
  // Cheap size check: bit length × log10(2) ≈ digits.
  if (n.toString(16).length * 1.2041 > Limits.integerDigits) {
    throw limitError(`${what} has more than ${Limits.integerDigits.toLocaleString('en-US')} digits`);
  }
  return n;
};

export function factorial(n: number): bigint {
  if (n > Limits.factorial) throw limitError(`Factorials are limited to n ≤ ${Limits.factorial.toLocaleString('en-US')}`);
  let result = 1n;
  for (let i = 2n; i <= BigInt(n); i++) result *= i;
  return result;
}

/** F(n) by fast doubling: O(log n) multiplications. F(0) = 0, F(1) = 1. Negative n uses F(−n) = (−1)^(n+1)·F(n). */
export function fibonacci(n: number): bigint {
  if (Math.abs(n) > Limits.fibonacci) {
    throw limitError(`Fibonacci numbers are limited to |n| ≤ ${Limits.fibonacci.toLocaleString('en-US')}`);
  }
  const neg = n < 0;
  const k = Math.abs(n);
  const fd = (m: number): [bigint, bigint] => {
    if (m === 0) return [0n, 1n];
    const [a, b] = fd(m >> 1);
    const c = a * (2n * b - a);
    const d = a * a + b * b;
    return m & 1 ? [d, c + d] : [c, d];
  };
  const f = fd(k)[0];
  return neg && k % 2 === 0 ? -f : f;
}

export function binomial(n: number, k: number): bigint {
  if (k < 0 || k > n) return 0n;
  k = Math.min(k, n - k);
  let r = 1n;
  for (let i = 1; i <= k; i++) {
    r = (r * BigInt(n - k + i)) / BigInt(i);
    if (i % 256 === 0) checkDigits(r, 'The result');
  }
  return checkDigits(r, 'The result');
}

export function permutations(n: number, k: number): bigint {
  if (k < 0 || k > n) return 0n;
  let r = 1n;
  for (let i = 0; i < k; i++) {
    r *= BigInt(n - i);
    if (i % 256 === 0) checkDigits(r, 'The result');
  }
  return checkDigits(r, 'The result');
}

/** Integer power with a size check, so 10^10^6 fails fast instead of eating memory. */
export function pow(base: bigint, exponent: bigint): bigint {
  if (exponent < 0n) throw usageError('The exponent must be non-negative for exact integer powers');
  const ab = abs(base);
  if (exponent === 0n) return 1n;
  if (ab <= 1n) return base === -1n ? (exponent % 2n === 1n ? -1n : 1n) : base;
  const digits = Number(exponent) * Math.log10(Number(ab) || 10 ** (ab.toString().length - 1));
  if (!Number.isFinite(digits) || digits > Limits.integerDigits) {
    throw limitError(`The result has more than ${Limits.integerDigits.toLocaleString('en-US')} digits`);
  }
  return base ** exponent;
}

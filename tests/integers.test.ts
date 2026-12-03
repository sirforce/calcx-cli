import { describe, expect, it } from 'vitest';
import { ExitCode, type CalcError } from '../src/core/errors.js';
import * as Z from '../src/core/integers.js';

const sieve = (n: number): boolean[] => {
  const prime = Array<boolean>(n + 1).fill(true);
  prime[0] = prime[1] = false;
  for (let i = 2; i * i <= n; i++) if (prime[i]) for (let j = i * i; j <= n; j += i) prime[j] = false;
  return prime;
};

describe('isPrime', () => {
  it('agrees with a sieve up to 100,000', () => {
    const truth = sieve(100_000);
    for (let n = 0; n <= 100_000; n++) expect(Z.isPrime(BigInt(n)), `${n}`).toBe(truth[n]);
  });

  it.each([
    561n, // Carmichael
    41041n, // Carmichael
    3215031751n, // strong pseudoprime to bases 2, 3, 5, 7
    3825123056546413051n, // strong pseudoprime to bases 2..23
    318665857834031151167461n, // strong pseudoprime to bases 2..37
    2n ** 64n + 1n,
  ])('rejects the tricky composite %s', (n) => {
    expect(Z.isPrime(n)).toBe(false);
  });

  it.each([2n ** 31n - 1n, 2n ** 61n - 1n, 2n ** 89n - 1n, 2n ** 127n - 1n, 18446744073709551557n, 1000000007n])(
    'accepts the prime %s',
    (n) => {
      expect(Z.isPrime(n)).toBe(true);
    },
  );
});

describe('factorize', () => {
  it.each([
    [1n, []],
    [2n, [2n]],
    [360n, [2n, 2n, 2n, 3n, 3n, 5n]],
    [600851475143n, [71n, 839n, 1471n, 6857n]],
    [2n ** 64n + 1n, [274177n, 67280421310721n]],
    [1000000007n * 998244353n, [998244353n, 1000000007n]],
  ])('%s', (n, expected) => {
    expect(Z.factorize(n)).toEqual(expected);
  });

  it('round-trips random products', () => {
    for (let i = 0; i < 50; i++) {
      const parts = Array.from({ length: 1 + (i % 4) }, (_, j) => BigInt(2 + ((i * 7919 + j * 104729) % 100_000)));
      const n = parts.reduce((a, b) => a * b, 1n);
      const f = Z.factorize(n);
      expect(f.reduce((a, b) => a * b, 1n)).toBe(n);
      for (const p of f) expect(Z.isPrime(p)).toBe(true);
    }
  });

  it('gives up cleanly on numbers with two huge prime factors', () => {
    const p = 2n ** 89n - 1n;
    const q = 2n ** 107n - 1n;
    let error: unknown;
    try {
      Z.factorize(p * q);
    } catch (e) {
      error = e;
    }
    expect((error as CalcError).exitCode).toBe(ExitCode.Limit);
  }, 20_000);
});

describe('modular arithmetic', () => {
  it('modPow matches repeated multiplication', () => {
    for (let b = -5n; b <= 5n; b++) {
      for (let e = 0n; e <= 12n; e++) {
        for (const m of [2n, 7n, 13n, 100n]) {
          expect(Z.modPow(b, e, m)).toBe(Z.mod(b ** e, m));
        }
      }
    }
  });

  it('modPow handles huge numbers exactly', () => {
    const p = 2n ** 127n - 1n;
    expect(Z.modPow(3n, p - 1n, p)).toBe(1n); // Fermat
  });

  it('modPow with a negative exponent uses the inverse', () => {
    expect(Z.modPow(2n, -1n, 7n)).toBe(4n);
  });

  it('modInverse', () => {
    expect(Z.modInverse(3n, 11n)).toBe(4n);
    expect(Z.modInverse(-3n, 11n)).toBe(7n);
    expect(() => Z.modInverse(6n, 9n)).toThrow(/no inverse/);
  });

  it('chineseRemainder, including non-coprime moduli', () => {
    expect(
      Z.chineseRemainder([
        [2n, 3n],
        [3n, 5n],
        [2n, 7n],
      ]),
    ).toEqual([23n, 105n]);
    expect(
      Z.chineseRemainder([
        [2n, 4n],
        [4n, 6n],
      ]),
    ).toEqual([10n, 12n]);
    expect(() =>
      Z.chineseRemainder([
        [1n, 4n],
        [2n, 6n],
      ]),
    ).toThrow(/no common solution/);
  });

  it('extendedGcd satisfies Bézout', () => {
    for (const [a, b] of [
      [240n, 46n],
      [-17n, 5n],
      [0n, 9n],
      [2n ** 80n, 3n ** 50n],
    ]) {
      const [g, x, y] = Z.extendedGcd(a, b);
      expect(a * x + b * y).toBe(g);
      expect(g).toBe(Z.gcd(a, b));
    }
  });

  it('totient', () => {
    expect([1n, 2n, 9n, 10n, 36n, 97n].map(Z.totient)).toEqual([1n, 1n, 6n, 4n, 12n, 96n]);
  });
});

describe('combinatorics', () => {
  it('factorial', () => {
    expect(Z.factorial(0)).toBe(1n);
    expect(Z.factorial(20)).toBe(2432902008176640000n);
    expect(Z.factorial(100).toString().length).toBe(158);
  });

  it('fibonacci by fast doubling', () => {
    const naive = [0n, 1n];
    for (let i = 2; i <= 300; i++) naive.push(naive[i - 1] + naive[i - 2]);
    for (let i = 0; i <= 300; i++) expect(Z.fibonacci(i)).toBe(naive[i]);
    expect(Z.fibonacci(-8)).toBe(-21n);
    expect(Z.fibonacci(-7)).toBe(13n);
  });

  it('binomial and permutations', () => {
    expect(Z.binomial(52, 5)).toBe(2598960n);
    expect(Z.binomial(100, 50)).toBe(100891344545564193334812497256n);
    expect(Z.permutations(10, 3)).toBe(720n);
    expect(Z.binomial(5, 6)).toBe(0n);
  });

  it('refuses results beyond the digit limit', () => {
    expect(() => Z.binomial(10_000_000, 5_000_000)).toThrow(/digits/);
    expect(() => Z.pow(10n, 1_000_000n)).toThrow(/digits/);
    expect(() => Z.factorial(100_000)).toThrow(/limited/);
  });

  it('pow edge cases', () => {
    expect(Z.pow(0n, 0n)).toBe(1n);
    expect(Z.pow(-1n, 3n)).toBe(-1n);
    expect(Z.pow(-1n, 4n)).toBe(1n);
    expect(Z.pow(1n, 10n ** 30n)).toBe(1n);
  });
});

describe('prime search', () => {
  it('nextPrime and prevPrime', () => {
    expect(Z.nextPrime(0n)).toBe(2n);
    expect(Z.nextPrime(2n)).toBe(3n);
    expect(Z.nextPrime(2n ** 64n)).toBe(2n ** 64n + 13n);
    expect(Z.prevPrime(2n ** 64n)).toBe(18446744073709551557n);
    expect(() => Z.prevPrime(2n)).toThrow(/no prime below/);
  });
});

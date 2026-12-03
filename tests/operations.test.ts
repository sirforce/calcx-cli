import { describe, expect, it } from 'vitest';
import { COMMANDS, findOperation, OPERATIONS, similarOperations } from '../src/ops/index.js';
import { usageOf } from '../src/ops/types.js';
import { convertUnits, findUnit, UNITS } from '../src/units.js';
import { calc, value } from './helpers.js';

const close = async (args: string, expected: number, digits = 9): Promise<void> => {
  expect(Number(await value(args))).toBeCloseTo(expected, digits);
};

describe('registry', () => {
  it('has unique names, summaries and examples for every operation', () => {
    const seen = new Set<string>();
    for (const op of OPERATIONS) {
      for (const name of [op.name, ...(op.aliases ?? [])]) {
        expect(seen.has(name), name).toBe(false);
        expect((COMMANDS as readonly string[]).includes(name), name).toBe(false);
        expect(name).toMatch(/^[a-z][a-z0-9-]*$/);
        seen.add(name);
      }
      expect(op.summary.length, op.name).toBeGreaterThan(5);
      expect(op.examples.length, op.name).toBeGreaterThan(0);
      expect(usageOf(op).startsWith(op.name)).toBe(true);
      expect(op.params.filter((p) => p.variadic).length).toBeLessThanOrEqual(1);
      if (op.params.some((p) => p.variadic)) expect(op.params[op.params.length - 1].variadic).toBe(true);
    }
  });

  it('suggests close names', () => {
    expect(similarOperations('sqrtt')).toContain('sqrt');
    expect(similarOperations('fibonaci')).toContain('fibonacci');
    expect(similarOperations('zzzzzz')).toEqual([]);
  });

  it('finds operations by alias', () => expect(findOperation('npr')?.name).toBe('permute'));
});

describe('arithmetic and statistics', () => {
  it.each([
    ['subtract 10 4 2', '4'],
    ['divide 1 3', '0.333333333333333'],
    ['idiv 7 -2', '-4'],
    ['mod 7 -3', '1'],
    ['median 4 1 3 2', '2.5'],
    ['mode 3 3 1 1 2', '1, 3'],
    ['variance --sample 1 2 3 4', '1.66666666666667'],
    ['range -5 5', '10'],
    ['count 1 1 1', '3'],
    ['percentile 0 5 1 3', '1'],
    ['percentile 100 5 1 3', '5'],
    ['nthroot -27 3', '-3'],
    ['log 100', '4.60517018598809'],
    ['round -2.5', '-3'],
  ])('%s → %s', async (args, expected) => {
    expect(await value(args, { tty: true })).toBe(expected);
  });

  it('sums long lists accurately', async () => {
    const stdin = Array(100_000).fill('0.1').join('\n');
    expect(await value('sum', { stdin })).toBe('10000');
    expect(await value('--full-precision sum', { stdin })).toBe('10000');
  });

  it.each([
    ['divide 1 0', /Division by zero/],
    ['idiv 1 0', /Division by zero/],
    ['mod 1 0', /zero/],
    ['geomean 1 -1', /positive/],
    ['stddev --sample 5', /at least 2/],
    ['percentile 101 1 2', /between 0 and 100/],
    ['percent 1 0', /zero/],
    ['percentchange 0 5', /zero/],
  ])('%s fails', async (args, message) => {
    const r = await calc(args);
    expect(r.code).not.toBe(0);
    expect(r.err).toMatch(message);
  });
});

describe('finance', () => {
  it('pmt and fv agree with each other (the loan is repaid)', async () => {
    const pmt = Number(await value('--full-precision pmt 10000 0.01 24'));
    await close(`fv -10000 0.01 24 ${pmt}`, 0, 6);
  });

  it('pv inverts fv', async () => close('pv 1628.89462677744 0.05 10', 1000, 8));
  it('zero rates', async () => {
    expect(await value('pmt 1200 0 12')).toBe('100');
    expect(await value('fv 100 0 12 10')).toBe('220');
  });
  it('apr and apy', async () => {
    expect(await value('apr 0.005 12')).toBe('0.06');
    await close('apy 0.05 365', 0.0512674964674, 12);
  });
  it('npv at the irr is zero', async () => {
    const r = await value('--full-precision irr -500 200 200 200');
    await close(`npv ${r} -500 200 200 200`, 0, 8);
  });
  it('irr needs a sign change', async () => {
    expect((await calc('irr 1 2 3')).err).toMatch(/negative and one positive/);
  });
  it('compound interest with tiny rates stays accurate', async () => close('--full-precision compound 1 1e-12 1 1', 1.000000000001, 15));
});

describe('number theory, combinatorics and bases', () => {
  it.each([
    ['gcd 0 5', '5'],
    ['lcm 0 5', '0'],
    ['modinv 7 26', '15'],
    ['crt 1 4 2 6', '-'],
    ['congruent 5 1 4', 'true'],
    ['divisors 1', '1'],
    ['totient 1', '1'],
    ['factor 1', ''],
    ['nextprime 2^61-1', '2305843009213693967'],
    ['tobinary -5', '-101'],
    ['fromhex -0x10', '-16'],
    ['frombinary 0b1_0000', '16'],
    ['tobase 255 2', '11111111'],
    ['frombase -ZZ 36', '-1295'],
    ['permute 5 0', '1'],
    ['combine 0 0', '1'],
    ['fib 0', '0'],
    ['triangular 0', '0'],
    ['fibonaccisum 0', '0'],
  ])('%s → %s', async (args, expected) => {
    if (expected === '-') {
      expect((await calc(args)).err).toMatch(/no common solution/);
      return;
    }
    expect(await value(args, { tty: true })).toBe(expected);
  });

  it.each([
    ['frombinary 102', /not a valid binary number/],
    ['fromhex xyz', /hexadecimal/],
    ['tobase 10 1', /between 2 and 36/],
    ['frombase 12 37', /between 2 and 36/],
    ['combine 2 3', /cannot be greater/],
    ['isprime 1.5', /integer/],
    ['factor 0', /positive/],
    ['crt 1 2 3', /at least 4/],
    ['crt 1 2 3 4 5', /pairs/],
    ['modpow 2 3 0', /zero/],
  ])('%s fails', async (args, message) => {
    expect((await calc(args)).err).toMatch(message);
  });

  it('primes --count', async () => {
    const xs = (await value('primes --count 1000')).split('\n');
    expect(xs.length).toBe(1000);
    expect(xs[999]).toBe('7919');
  });
});

describe('sequences and series', () => {
  it.each([
    ['arithmetic 1 0.5 3', '2'],
    ['geometric 3 -2 4', '-24'],
    ['sumgeometric 5 1 4', '20'],
    ['series geometric 1 0.5 10', '1.998046875'],
    ['series arithmetic 10 -2 1', '30'],
    ['series arithmetic 1 1 0', '0'],
    ['series squares -2 2', '10'],
    ['series cubes -2 3', '27'],
    ['taylor cos 0 5', '1'],
    ['taylor ln 0.5 60', '0.405465108108164'],
    ['zeta 4', '1.08232323371114'],
    ['zeta 2 100000', '1.64493406684823'],
    ['harmonic 0', '0'],
    ['harmonic 10000000', '16.6953113658599'],
  ])('%s → %s', async (args, expected) => {
    expect(await value(args, { tty: true })).toBe(expected);
  });

  it.each([
    ['zeta 1', /s > 1/],
    ['taylor ln 2 5', /converges/],
    ['taylor tan 1 5', /one of exp, sin, cos, ln/],
    ['series arithmetic 1 0 5', /step cannot be zero/],
    ['arithmetic 1 1 0', /at least 1/],
    ['fib --sequence 2000000', /limited/],
  ])('%s fails', async (args, message) => {
    expect((await calc(args)).err).toMatch(message);
  });
});

describe('geometry', () => {
  it.each([
    ['distance 0 0 0 1 2 2', '3'],
    ['midpoint 0 0 0 2 4 6 -o text', '(1, 2, 3)'],
    ['area 0 0 1 0 1 1 0 1', '1'],
    ['area 0 0 0 1 1 1 1 0', '1'],
    ['perimeter 0 0 1 0 1 1 0 1', '4'],
  ])('%s → %s', async (args, expected) => {
    expect(await value(args)).toBe(expected);
  });

  it.each([
    ['distance 0 0 1', /at least 4/],
    ['distance 0 0 1 1 1', /4 numbers/],
    ['slope 1 1 1 5', /vertical/],
    ['area 0 0 1 1', /at least 6/],
    ['area 0 0 1 1 2 2 3', /odd number/],
    ['circlearea -1', /negative/],
  ])('%s fails', async (args, message) => {
    expect((await calc(args)).err).toMatch(message);
  });
});

describe('units', () => {
  it('every unit converts to itself and round-trips through its base', () => {
    for (const unit of UNITS) {
      expect(convertUnits(7, unit.name, unit.name)).toBeCloseTo(7, 12);
      const other = UNITS.find((u) => u.category === unit.category && u !== unit)!;
      expect(convertUnits(convertUnits(3, unit.name, other.name), other.name, unit.name)).toBeCloseTo(3, 9);
    }
  });

  it.each([
    [1, 'mile', 'km', 1.609344],
    [1, 'inch', 'cm', 2.54],
    [1, 'lb', 'kg', 0.45359237],
    [1, 'gal', 'L', 3.785411784],
    [1, 'cup', 'floz', 8],
    [1, 'tbsp', 'tsp', 3],
    [1, 'acre', 'ft2', 43560],
    [1, 'KiB', 'B', 1024],
    [1, 'MB', 'Mb', 8],
    [1, 'Gbit', 'MB', 125],
    [0, 'C', 'F', 32],
    [-40, 'F', 'C', -40],
    [0, 'K', 'C', -273.15],
    [100, 'kph', 'mph', 62.13711922373339],
    [1, 'atm', 'psi', 14.695948775513449],
    [1, 'kWh', 'J', 3.6e6],
    [180, 'deg', 'rad', Math.PI],
    [1, 'day', 'h', 24],
    [1, 'year', 'day', 365.2425],
  ])('%s %s = %s %s', (v, from, to, expected) => {
    expect(convertUnits(v, from, to)).toBeCloseTo(expected, 9);
  });

  it('prefers exact-case aliases where case matters', () => {
    expect(findUnit('MB').name).toBe('megabyte');
    expect(findUnit('Mb').name).toBe('megabit');
    expect(findUnit('KILOMETERS').name).toBe('kilometer');
  });

  it('rejects temperatures below absolute zero', () => expect(() => convertUnits(-500, 'F', 'C')).toThrow(/absolute zero/));
  it('suggests similar units', async () => expect((await calc('convert 1 kilo m')).err).toMatch(/Did you mean: .*kilometer/));
});

describe('calculus', () => {
  it.each([
    ['derivative "x^2" 3', 6],
    ['derivative "ln(x)" 2', 0.5],
    ['derivative "sqrt(x)" 4', 0.25],
    ['derivative "x^3" 0', 0],
    ['integrate "1/x" 1 e', 1],
    ['integrate "4/(1+x^2)" 0 1', Math.PI],
    ['integrate "x^2" 3 0', -9],
    ['integrate "x^2" 0 3 100', 9],
    ['root "x^3 - 2x - 5" 2', 2.0945514815423265],
    ['root "exp(x) - 2" 0 5', Math.LN2],
    ['root "x^2 - 4" -10', -2],
    ['maximize "sin(x)" 0 pi', 1],
    ['minimize "(x - 2)^2 + 1" -10 10', 1],
  ])('%s ≈ %s', async (args, expected) => close(args, expected, 9));

  it.each([
    ['integrate "1/x" -1 1', /undefined .*diverge/],
    ['root "x^2 + 1" 0', /No root/],
    ['root "x^2 + 1" 0 1', /same sign/],
    ['limit "1/x" 0', /infinite/],
    ['limit "sin(1/x)" 0', /oscillates|doesn't settle/],
    ['limit "abs(x)/x" 0', /does not exist/],
    ['derivative "y^2" 1', /Unknown name 'y'/],
  ])('%s fails', async (args, message) => {
    expect((await calc(args)).err).toMatch(message);
  });

  it('limit from one side', async () => {
    expect(await value('limit "abs(x)/x" 0 right')).toBe('1');
    expect(await value('limit "abs(x)/x" 0 left')).toBe('-1');
  });

  it('respects degree mode inside functions', async () => close('-d derivative "sin(x)" 0', Math.PI / 180, 12));
});

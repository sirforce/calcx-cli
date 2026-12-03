import { describe, expect, it } from 'vitest';
import { createContext } from '../src/core/context.js';
import { CalcError, ExitCode, Limits } from '../src/core/errors.js';
import { compileFunction, evaluate } from '../src/expr/evaluate.js';
import { FUNCTIONS, roundTo } from '../src/expr/functions.js';

const ev = (s: string, ctx = createContext()): number | boolean | bigint => evaluate(s, ctx);
const num = (s: string): number => Number(ev(s));

function fails(s: string, code: number, message?: RegExp): void {
  let error: unknown;
  try {
    ev(s);
  } catch (e) {
    error = e;
  }
  expect(error, `${s} should fail`).toBeInstanceOf(CalcError);
  expect((error as CalcError).exitCode).toBe(code);
  if (message) expect((error as CalcError).message).toMatch(message);
}

describe('numbers', () => {
  it.each([
    ['42', 42n],
    ['3.25', 3.25],
    ['.5', 0.5],
    ['6.02e23', 602000000000000000000000n],
    ['1e-9', 1e-9],
    ['1E+3', 1000n],
    ['1_000_000', 1000000n],
    ['0xff', 255n],
    ['0XFF', 255n],
    ['0b1010', 10n],
    ['0o17', 15n],
    ['0x_ff'.replace('_', ''), 255n],
  ])('%s', (s, expected) => {
    expect(ev(s)).toEqual(expected);
  });

  it.each(['1..2', '1.2.3', '0x', '0b2', '1__0', '1_', '0xfg'])('rejects %s', (s) => fails(s, ExitCode.Usage));
});

describe('operators and precedence', () => {
  it.each([
    ['2 + 3 * 4', 14],
    ['(2 + 3) * 4', 20],
    ['10 - 4 - 3', 3],
    ['2 * 3 / 4', 1.5],
    ['2^3^2', 512],
    ['2**3**2', 512],
    ['-2^2', -4],
    ['(-2)^2', 4],
    ['2^-1', 0.5],
    ['-3 % 2', -1],
    ['7 % 3', 1],
    ['5!', 120],
    ['3!^2', 36],
    ['2^3!', 64],
    ['--3', 3],
    ['+-+3', -3],
    ['2pi', 2 * Math.PI],
    ['3(4 + 1)', 15],
    ['(1 + 1)(2 + 2)', 8],
    ['2 3 + 0'.replace(' 3', ''), 2],
  ])('%s = %s', (s, expected) => {
    expect(num(s)).toBeCloseTo(expected, 12);
  });

  it('implicit multiplication shares * precedence (left to right)', () => {
    expect(num('1/2pi')).toBeCloseTo(Math.PI / 2, 12);
    expect(num('6/2(1+2)')).toBe(9);
  });

  it.each([
    ['3 > 2', true],
    ['3 < 2', false],
    ['2 <= 2', true],
    ['2 >= 3', false],
    ['1 + 1 == 2', true],
    ['1 != 1', false],
    ['1 < 2 && 2 < 3', true],
    ['1 > 2 || 2 > 3', false],
    ['!0', true],
    ['!(1 == 1)', false],
    ['0.1 + 0.2 == 0.3', false],
  ])('%s is %s', (s, expected) => {
    expect(ev(s)).toBe(expected);
  });

  it('short-circuits && and ||', () => {
    expect(ev('0 && 1/0')).toBe(false);
    expect(ev('1 || 1/0')).toBe(true);
  });

  it('distinguishes prefix not from postfix factorial', () => {
    expect(ev('!3')).toBe(false);
    expect(num('3!')).toBe(6);
    expect(num('3! + 1')).toBe(7);
  });

  it.each([
    ['0xF0 | 0x0F', 255n],
    ['0xFF & 0x0F', 15n],
    ['1 << 10', 1024n],
    ['1024 >> 3', 128n],
    ['~0', -1n],
    ['xor(0b1100, 0b1010)', 6n],
    ['1 << 70', 1180591620717411303424n],
  ])('bitwise %s', (s, expected) => {
    expect(ev(s)).toBe(expected);
  });

  it('bitwise operators need integers', () => fails('1.5 & 1', ExitCode.Usage, /integer/));

  it.each(['×', '·', '÷', '−'])('accepts the Unicode operator %s', (op) => {
    expect(Number.isFinite(num(`6 ${op} 2`))).toBe(true);
  });
});

describe('exact integers', () => {
  it.each([
    ['2^64', 18446744073709551616n],
    ['2^64 - 1', 18446744073709551615n],
    ['30!', 265252859812191058636308480000000n],
    ['0xFFFFFFFFFFFFFFFF + 1', 18446744073709551616n],
    ['10/2', 5n],
    ['-7 % 3', -1n],
    ['gcd(2^40, 6^20)', 1048576n],
    ['abs(-2^70)', 1180591620717411303424n],
  ])('%s', (s, expected) => {
    expect(ev(s)).toBe(expected);
  });

  it('falls back to doubles for non-integer expressions', () => {
    expect(ev('7/2')).toBe(3.5);
    expect(ev('2^0.5')).toBeCloseTo(Math.SQRT2, 15);
    expect(ev('2^-2')).toBe(0.25);
  });

  it('keeps exact integers in variables', () => {
    const ctx = createContext();
    ev('x = 2^64', ctx);
    expect(ev('x + 1', ctx)).toBe(18446744073709551617n);
  });

  it('limits huge powers', () => fails('10^(10^6)', ExitCode.Limit));

  it('computes huge factorials exactly', () => expect(String(ev('171!')).length).toBe(310));
});

describe('functions', () => {
  it.each([
    ['sqrt(16)', 4],
    ['cbrt(-27)', -3],
    ['root(32, 5)', 2],
    ['root(-8, 3)', -2],
    ['abs(-3)', 3],
    ['sign(-2)', -1],
    ['exp(0)', 1],
    ['ln(e)', 1],
    ['log(e)', 1],
    ['log(1000, 10)', 3],
    ['log2(8)', 3],
    ['log10(0.001)', -3],
    ['hypot(3, 4)', 5],
    ['sin(pi/2)', 1],
    ['cos(0)', 1],
    ['tan(pi/4)', 1],
    ['asin(1)', Math.PI / 2],
    ['acos(1)', 0],
    ['atan(1)', Math.PI / 4],
    ['atan2(1, 1)', Math.PI / 4],
    ['sinh(0)', 0],
    ['cosh(0)', 1],
    ['tanh(0)', 0],
    ['asinh(0)', 0],
    ['acosh(1)', 0],
    ['atanh(0)', 0],
    ['deg(pi)', 180],
    ['rad(180)', Math.PI],
    ['floor(-1.5)', -2],
    ['ceil(-1.5)', -1],
    ['trunc(-1.5)', -1],
    ['round(2.5)', 3],
    ['round(-2.5)', -3],
    ['round(1.005, 2)', 1.01],
    ['round(1234.5, -2)', 1200],
    ['clamp(15, 0, 10)', 10],
    ['min(3, 1, 2)', 1],
    ['max(3, 1, 2)', 3],
    ['sum(1, 2, 3)', 6],
    ['mean(1, 2, 3, 4)', 2.5],
    ['avg(2, 4)', 3],
    ['mod(-7, 3)', 2],
    ['pow(2, 10)', 1024],
    ['factorial(5)', 120],
    ['fact(0)', 1],
    ['ncr(5, 2)', 10],
    ['comb(52, 5)', 2598960],
    ['npr(5, 2)', 20],
    ['perm(10, 3)', 720],
    ['lcm(4, 6)', 12],
    ['tau', 2 * Math.PI],
    ['phi', (1 + Math.sqrt(5)) / 2],
    ['π', Math.PI],
  ])('%s = %s', (s, expected) => {
    expect(num(s)).toBeCloseTo(expected, 12);
  });

  it('isprime returns a boolean', () => {
    expect(ev('isprime(97)')).toBe(true);
    expect(ev('isprime(91)')).toBe(false);
  });

  it.each([
    ['sqrt(-1)', /negative/],
    ['ln(0)', /positive/],
    ['log(8, 1)', /base/],
    ['asin(2)', /−1 ≤ x ≤ 1/],
    ['acosh(0)', /x ≥ 1/],
    ['atanh(1)', /−1 < x < 1/],
    ['root(-16, 4)', /even root/],
    ['1/0', /Division by zero/],
    ['5 % 0', /Modulo by zero/],
    ['0^-1', /negative power/],
    ['(-8)^(1/3)', /not a real number/],
    ['171! + 0.5', /too large/],
    ['mod(5, 0)', /zero/],
  ])('%s fails', (s, message) => fails(s, ExitCode.CalculationError, message));

  it.each([
    ['sqrt(1, 2)', /takes 1 argument/],
    ['log()', /takes 1 to 2/],
    ['max()', /at least 1/],
    ['nosuch(1)', /Unknown name 'nosuch'/],
    ['sin', /is a function/],
    ['(-1)!', /non-negative/],
    ['2.5!', /integer/],
  ])('%s is a usage error', (s, message) => fails(s, ExitCode.Usage, message));

  it('every function has a signature and summary', () => {
    for (const f of FUNCTIONS) {
      expect(f.signature).toMatch(new RegExp(`^${f.name}\\(`));
      expect(f.summary.length, f.name).toBeGreaterThan(2);
    }
  });

  it('honours degree mode', () => {
    const ctx = createContext({ angle: 'deg' });
    expect(ev('sin(30)', ctx)).toBeCloseTo(0.5, 15);
    expect(ev('sin(180)', ctx)).toBe(0);
    expect(ev('cos(90)', ctx)).toBe(0);
    expect(ev('asin(1)', ctx)).toBeCloseTo(90, 12);
    expect(() => ev('tan(90)', ctx)).toThrow(/undefined/);
  });

  it('removes trigonometric rounding noise at multiples of π', () => {
    expect(ev('sin(pi)')).toBe(0);
    expect(ev('cos(pi/2)')).toBe(0);
    expect(ev('sin(1e-20)')).toBe(1e-20); // small inputs keep their genuinely small results
  });

  it('roundTo rounds half away from zero on decimal digits', () => {
    expect(roundTo(2.675, 2)).toBe(2.68);
    expect(roundTo(-2.675, 2)).toBe(-2.68);
    expect(roundTo(1e-7, 8)).toBe(1e-7);
    expect(roundTo(123.456, 0)).toBe(123);
  });
});

describe('statements and variables', () => {
  it('assigns and reads variables', () => {
    const ctx = createContext();
    expect(ev('r = 3; pi * r^2', ctx)).toBeCloseTo(28.274333882308138, 12);
    expect(ctx.vars.get('r')).toBe(3n);
    expect(ev('r + 1', ctx)).toBe(4n);
  });

  it('protects constants and function names', () => {
    fails('pi = 3', ExitCode.Usage, /constant/);
    fails('sin = 1', ExitCode.Usage, /function/);
    fails('true = 1', ExitCode.Usage, /reserved/);
  });

  it('reports unknown names with their position', () => fails('2 + foo', ExitCode.Usage, /Unknown name 'foo' at position 5/));

  it('ignores # comments', () => expect(num('1 + 2 # three')).toBe(3));
});

describe('syntax errors', () => {
  it.each([
    ['', /empty/],
    ['   ', /empty/],
    ['2 +', /ends too early/],
    ['(1 + 2', /Expected '\)'/],
    ['1 + 2)', /Unexpected '\)'/],
    ['2 3', /Unexpected '3'/],
    ['* 2', /Unexpected '\*'/],
    ['1 $ 2', /Unexpected character '\$'/],
    ['1 \u0007 2', /U\+0007/],
    ['max(1,', /ends too early/],
  ])('%j', (s, message) => fails(s, ExitCode.Usage, message));

  it('limits expression length', () => fails('1+'.repeat(Limits.expressionLength), ExitCode.Usage, /longer than/));

  it('limits nesting depth instead of overflowing the stack', () => {
    fails('('.repeat(4_000) + '1' + ')'.repeat(4_000), ExitCode.Usage, /nested/);
    fails('-'.repeat(9_000) + '1', ExitCode.Usage, /nested/);
    fails('2^'.repeat(4_000) + '2', ExitCode.Usage, /nested/);
  });
});

describe('compileFunction', () => {
  const ctx = createContext();
  it.each([
    ['x^2 - 4', 3, 5],
    ['f(x) = x^2', 3, 9],
    ['g(t) = 2t + 1', 3, 7],
    ['sin', 0, 0],
    ['exp', 0, 1],
    ['3x^2', 2, 12],
    ['max(x, 1)', 0, 1],
  ])('%s at %s', (src, x, expected) => {
    expect(compileFunction(src, ctx)(x)).toBeCloseTo(expected, 12);
  });

  it('never substitutes text, so names containing x keep working', () => {
    expect(compileFunction('exp(x) + max(x, 0)', ctx)(1)).toBeCloseTo(Math.E + 1, 12);
  });

  it('reports unknown variables as usage errors', () => {
    expect(() => compileFunction('y^2', ctx)).toThrow(/Unknown name 'y'.*f\(x\)/);
  });
});

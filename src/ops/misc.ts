import { calcError, limitError, Limits, usageError } from '../core/errors.js';
import { point } from '../core/value.js';
import { compileFunction, evaluate } from '../expr/evaluate.js';
import { convertUnits, findUnit } from '../units.js';
import { count, num, nums, optional, text } from './params.js';
import type { Operation } from './types.js';

const n = (v: unknown): number => v as number;

// ---------------------------------------------------------------- geometry

function points(coords: number[], op: string): number[][] {
  if (coords.length % 2) throw usageError(`${op} takes x y pairs, got an odd number of coordinates`);
  if (coords.length < 6) throw usageError(`${op} needs at least 3 points (6 numbers)`);
  const out: number[][] = [];
  for (let i = 0; i < coords.length; i += 2) out.push([coords[i], coords[i + 1]]);
  return out;
}

function twoPoints(coords: number[], op: string): [number[], number[]] {
  if (coords.length !== 4 && coords.length !== 6) throw usageError(`${op} takes 4 numbers (x1 y1 x2 y2) or 6 (x1 y1 z1 x2 y2 z2)`);
  const d = coords.length / 2;
  return [coords.slice(0, d), coords.slice(d)];
}

const nonNegative = (r: number, what: string): number => {
  if (r < 0) throw usageError(`The ${what} must not be negative`);
  return r;
};

export const geometry: Operation[] = [
  {
    name: 'distance',
    category: 'Geometry',
    summary: 'Distance between two points in 2D or 3D',
    params: [nums('coordinates', 4)],
    stdin: 'none',
    examples: [
      ['calc distance 0 0 3 4', '5'],
      ['calc distance 1 2 3 4 6 15', '13'],
    ],
    run: ({ args: [c] }) => {
      const [p, q] = twoPoints(c as number[], 'distance');
      return Math.hypot(...p.map((x, i) => q[i] - x));
    },
  },
  {
    name: 'midpoint',
    category: 'Geometry',
    summary: 'Midpoint of two points in 2D or 3D',
    params: [nums('coordinates', 4)],
    stdin: 'none',
    examples: [
      ['calc midpoint 0 0 4 6', '(2, 3)'],
      ['calc midpoint 0 0 4 6 -o raw', '2 3'],
    ],
    run: ({ args: [c] }) => {
      const [p, q] = twoPoints(c as number[], 'midpoint');
      return point(...p.map((x, i) => (x + q[i]) / 2));
    },
  },
  {
    name: 'slope',
    category: 'Geometry',
    summary: 'Slope of the line through (x1, y1) and (x2, y2)',
    params: [num('x1'), num('y1'), num('x2'), num('y2')],
    stdin: 'none',
    examples: [['calc slope 1 2 3 8', '3']],
    run: ({ args: [x1, y1, x2, y2] }) => {
      if (x1 === x2) throw calcError('The slope of a vertical line is undefined');
      return (n(y2) - n(y1)) / (n(x2) - n(x1));
    },
  },
  {
    name: 'area',
    aliases: ['polygonarea'],
    category: 'Geometry',
    summary: 'Area of a polygon from its vertices in order (shoelace formula)',
    params: [nums('x y', 6)],
    stdin: 'none',
    examples: [['calc area 0 0 4 0 4 3', '6']],
    run: ({ args: [c] }) => {
      const ps = points(c as number[], 'area');
      let twice = 0;
      ps.forEach(([x, y], i) => {
        const [x2, y2] = ps[(i + 1) % ps.length];
        twice += x * y2 - x2 * y;
      });
      return Math.abs(twice) / 2;
    },
  },
  {
    name: 'perimeter',
    category: 'Geometry',
    summary: 'Perimeter of a polygon from its vertices in order',
    params: [nums('x y', 6)],
    stdin: 'none',
    examples: [['calc perimeter 0 0 4 0 4 3', '12']],
    run: ({ args: [c] }) => {
      const ps = points(c as number[], 'perimeter');
      return ps.reduce((sum, [x, y], i) => {
        const [x2, y2] = ps[(i + 1) % ps.length];
        return sum + Math.hypot(x2 - x, y2 - y);
      }, 0);
    },
  },
  {
    name: 'circlearea',
    category: 'Geometry',
    summary: 'Area of a circle: πr²',
    params: [num('radius')],
    stdin: 'each',
    examples: [['calc circlearea 2', '12.5663706143592']],
    run: ({ args: [r] }) => Math.PI * nonNegative(n(r), 'radius') ** 2,
  },
  {
    name: 'circumference',
    category: 'Geometry',
    summary: 'Circumference of a circle: 2πr',
    params: [num('radius')],
    stdin: 'each',
    examples: [['calc circumference 1', '6.28318530717959']],
    run: ({ args: [r] }) => 2 * Math.PI * nonNegative(n(r), 'radius'),
  },
  {
    name: 'hypotenuse',
    category: 'Geometry',
    summary: 'Hypotenuse of a right triangle from its two legs',
    params: [num('a'), num('b')],
    stdin: 'none',
    examples: [['calc hypotenuse 5 12', '13']],
    run: ({ args: [a, b] }) => Math.hypot(n(a), n(b)),
  },
];

// ---------------------------------------------------------------- units

export const units: Operation[] = [
  {
    name: 'convert',
    category: 'Units',
    summary: 'Convert between units: length, area, volume, mass, time, speed, data, temperature, energy, pressure, angle',
    details:
      "Unit names are case-insensitive except where case matters (MB is megabytes, Mb megabits). An optional 'to' or 'in' between the units is ignored. Run 'calc units' for the list.",
    params: [num('value'), text('from'), text('to')],
    stdin: 'each',
    examples: [
      ['calc convert 100 km mi', '62.1371192237334'],
      ['calc convert 98.6 F C', '37'],
      ['calc convert 1 GiB MB', '1073.741824'],
      ['calc convert 5 ft to m', '1.524'],
    ],
    run: ({ args: [v, from, to] }) => convertUnits(n(v), from as string, to as string),
  },
];

/** Accepts "convert 5 km to mi" by dropping a connecting word between the unit names. */
export function normalizeConvertArgs(args: string[]): string[] {
  if (args.length === 4 && ['to', 'in', 'as', 'into'].includes(args[2].toLowerCase())) {
    try {
      findUnit(args[2]);
    } catch {
      return [args[0], args[1], args[3]];
    }
  }
  return args;
}

// ---------------------------------------------------------------- calculus

const MAX_EVALUATIONS = 2_000_000;

/**
 * Numerical methods are only accurate to so many digits; rounding to those digits prints 12 rather than
 * 11.9999999999999: roots to 14 significant digits, integrals to 12, derivatives to 10.
 */
const significant = (x: number, digits: number): number => (x === 0 ? 0 : Number(x.toPrecision(digits)));

function derivative(f: (x: number) => number, x: number, h0?: number): number {
  // Central differences with Richardson extrapolation (Ridders' method): ~10 correct digits.
  let h = h0 ?? 0.1 * (x === 0 ? 1 : Math.min(1, Math.abs(x)));
  const table: number[][] = [];
  let best = NaN;
  let error = Infinity;
  for (let i = 0; i < 10; i++, h /= 1.4) {
    table[i] = [(f(x + h) - f(x - h)) / (2 * h)];
    let factor = 1.96;
    for (let j = 1; j <= i; j++, factor *= 1.96) {
      table[i][j] = (table[i][j - 1] * factor - table[i - 1][j - 1]) / (factor - 1);
      const e = Math.max(Math.abs(table[i][j] - table[i][j - 1]), Math.abs(table[i][j] - table[i - 1][j - 1]));
      if (e <= error) {
        error = e;
        best = table[i][j];
      }
    }
    if (i > 0 && Math.abs(table[i][i] - table[i - 1][i - 1]) >= 2 * error) break;
  }
  if (!Number.isFinite(best)) best = table[0][0];
  if (!Number.isFinite(best)) throw calcError(`f is not differentiable at ${x}`);
  return best;
}

function integrate(f: (x: number) => number, a: number, b: number, intervals?: number): number {
  if (a === b) return 0;
  if (intervals !== undefined) {
    // Composite Simpson's rule with a fixed (even) number of intervals.
    const m = intervals + (intervals % 2);
    if (m < 2) throw usageError('Use at least 2 intervals');
    if (m > Limits.iterations) throw limitError(`intervals is limited to ${Limits.iterations.toLocaleString('en-US')}`);
    const h = (b - a) / m;
    let s = f(a) + f(b);
    for (let i = 1; i < m; i++) s += f(a + i * h) * (i % 2 ? 4 : 2);
    return (s * h) / 3;
  }
  // Adaptive Simpson's rule with an evaluation budget.
  let evaluations = 0;
  const F = (x: number): number => {
    if (++evaluations > MAX_EVALUATIONS) throw limitError("The integral didn't converge within the evaluation limit");
    let y: number;
    try {
      y = f(x);
    } catch (e) {
      throw calcError(`f(${x}) is undefined (${(e as Error).message.toLowerCase()}): the integral may diverge`);
    }
    if (!Number.isFinite(y)) throw calcError(`f(${x}) is not finite: the integral may diverge`);
    return y;
  };
  const simpson = (fa: number, fm: number, fb: number, w: number): number => ((fa + 4 * fm + fb) * w) / 6;
  const step = (lo: number, hi: number, fa: number, fm: number, fb: number, whole: number, eps: number, depth: number): number => {
    const m = (lo + hi) / 2;
    const lm = (lo + m) / 2;
    const rm = (m + hi) / 2;
    const flm = F(lm);
    const frm = F(rm);
    const left = simpson(fa, flm, fm, m - lo);
    const right = simpson(fm, frm, fb, hi - m);
    const delta = left + right - whole;
    if (depth <= 0 || Math.abs(delta) <= 15 * eps) return left + right + delta / 15;
    return step(lo, m, fa, flm, fm, left, eps / 2, depth - 1) + step(m, hi, fm, frm, fb, right, eps / 2, depth - 1);
  };
  const fa = F(a);
  const fb = F(b);
  const fm = F((a + b) / 2);
  const whole = simpson(fa, fm, fb, b - a);
  return step(a, b, fa, fm, fb, whole, 1e-12 * Math.max(1, Math.abs(whole)), 50);
}

function findRoot(f: (x: number) => number, guess: number, other?: number): number {
  const tol = (x: number): number => 1e-14 * Math.max(1, Math.abs(x));
  const bisect = (lo: number, hi: number): number => {
    let flo = f(lo);
    for (let i = 0; i < 200; i++) {
      const mid = (lo + hi) / 2;
      const fm = f(mid);
      if (fm === 0 || hi - lo < tol(mid)) return mid;
      if (Math.sign(fm) === Math.sign(flo)) {
        lo = mid;
        flo = fm;
      } else hi = mid;
    }
    return (lo + hi) / 2;
  };
  if (other !== undefined) {
    const [lo, hi] = guess < other ? [guess, other] : [other, guess];
    if (Math.sign(f(lo)) === Math.sign(f(hi)) && f(lo) !== 0) {
      throw calcError(`f has the same sign at ${lo} and ${hi}; give a range where it changes sign`);
    }
    return f(lo) === 0 ? lo : bisect(lo, hi);
  }
  // Newton's method from the guess.
  let x = guess;
  for (let i = 0; i < 100; i++) {
    const fx = f(x);
    if (fx === 0) return x;
    const d = derivative(f, x);
    if (!Number.isFinite(d) || d === 0) break;
    const next = x - fx / d;
    if (!Number.isFinite(next)) break;
    if (Math.abs(next - x) <= tol(x)) return Math.abs(f(next)) <= Math.abs(fx) ? next : x;
    x = next;
  }
  // Fall back to searching outward from the guess for a sign change.
  let width = Math.max(1, Math.abs(guess)) / 10;
  const f0 = f(guess);
  for (let i = 0; i < 60; i++, width *= 1.6) {
    for (const edge of [guess - width, guess + width]) {
      const fe = f(edge);
      if (Number.isFinite(fe) && Math.sign(fe) !== Math.sign(f0)) return bisect(Math.min(guess, edge), Math.max(guess, edge));
    }
  }
  throw calcError(`No root found near ${guess}; try another starting point, or give a range: calc root "f" <a> <b>`);
}

function limit(f: (x: number) => number, a: number, side?: string): number {
  const scale = Math.max(1, Math.abs(a));
  const approach = (dir: number): number => {
    // f at a ± h for h = 0.1, 0.05, 0.025, … (scaled to a), stopping before rounding noise dominates.
    const ys: number[] = [];
    for (let k = 0; k <= 11; k++) {
      const y = f(a + dir * scale * 0.1 * 2 ** -k);
      if (Number.isFinite(y)) ys.push(y);
      else if (ys.length > 0) break;
    }
    const where = `${a}${side ? ` from the ${side}` : ''}`;
    if (ys.length < 6) throw calcError(`The limit at ${where} does not exist or is infinite`);
    const d = ys.slice(1).map((y, i) => y - ys[i]);
    const ratios = d
      .slice(-5)
      .map((x, i, arr) => (i === 0 ? NaN : x / arr[i - 1]))
      .slice(1);
    const noise = 1e-6 * Math.max(1, Math.abs(ys[ys.length - 1]));
    const significantRatios = d.map((x, i) => (i === 0 || Math.abs(x) < noise || Math.abs(d[i - 1]) < noise ? NaN : x / d[i - 1]));
    // Steps that don't shrink, all in one direction: f grows without bound.
    if (ratios.every((r) => r >= 0.9) && d.slice(-4).every((x) => x !== 0)) throw calcError(`The limit at ${where} is infinite`);
    // Approached from one side, a smooth f converges monotonically; steps that change direction mean f
    // oscillates (x·sin(1/x)), and no extrapolation can be trusted.
    if (significantRatios.some((r) => Number.isFinite(r) && r <= 0)) {
      throw calcError(`Couldn't find the limit at ${where}: f oscillates near it`);
    }
    // Near a removable singularity the values converge geometrically, whatever the order (x + 2 like h,
    // sin(x)/x like h², sqrt(x) like √h). Aitken's Δ² extrapolates that to h = 0.
    const aitken = ys.slice(2).map((y, i) => {
      const d1 = ys[i + 1] - ys[i];
      const d2 = y - ys[i + 1];
      return d2 === d1 ? y : y - (d2 * d2) / (d2 - d1);
    });
    let value = ys[ys.length - 1];
    let error = Math.abs(d[d.length - 1]);
    for (let i = 1; i < aitken.length; i++) {
      const e = Math.abs(aitken[i] - aitken[i - 1]);
      if (Number.isFinite(aitken[i]) && e <= error) {
        error = e;
        value = aitken[i];
      }
    }
    if (error === 0) return value;
    if (error > 1e-6 * Math.max(1, Math.abs(value))) {
      throw calcError(`Couldn't find the limit at ${where}: f doesn't settle near it (it may oscillate, or not exist)`);
    }
    // Round to the digits the extrapolation agrees on.
    const place = 10 ** Math.ceil(Math.log10(error * 2));
    return Math.round(value / place) * place;
  };
  const round = (x: number): number => significant(x, 10);
  if (side === 'left') return round(approach(-1));
  if (side === 'right') return round(approach(1));
  const left = approach(-1);
  const right = approach(1);
  if (Math.abs(left - right) > 1e-6 * Math.max(1, Math.abs(left), Math.abs(right))) {
    throw calcError(
      `The limit at ${a} does not exist: from the left ≈ ${Number(left.toPrecision(6))}, from the right ≈ ${Number(right.toPrecision(6))}`,
    );
  }
  return round((left + right) / 2);
}

function optimize(f: (x: number) => number, a: number, b: number, sign: 1 | -1): { x: number; value: number } {
  if (a > b) [a, b] = [b, a];
  const g = (x: number): number => sign * f(x);
  // Coarse scan, then golden-section refinement around the best sample.
  const steps = 2000;
  let bestX = a;
  let best = -Infinity;
  for (let i = 0; i <= steps; i++) {
    const x = a + ((b - a) * i) / steps;
    const y = g(x);
    if (Number.isFinite(y) && y > best) {
      best = y;
      bestX = x;
    }
  }
  if (best === -Infinity) throw calcError('f is undefined on the whole interval');
  let lo = Math.max(a, bestX - (b - a) / steps);
  let hi = Math.min(b, bestX + (b - a) / steps);
  const ratio = (Math.sqrt(5) - 1) / 2;
  for (let i = 0; i < 100 && hi - lo > 1e-15 * Math.max(1, Math.abs(bestX)); i++) {
    const x1 = hi - ratio * (hi - lo);
    const x2 = lo + ratio * (hi - lo);
    if (g(x1) > g(x2)) hi = x2;
    else lo = x1;
  }
  const x = (lo + hi) / 2;
  const refined = Number.isFinite(g(x)) && g(x) >= best ? x : bestX;
  return { x: refined, value: f(refined) };
}

const FX = text('f(x)');
const AT = { name: 'at', summary: 'Print the x where the extreme value occurs instead of the value' };

export const calculus: Operation[] = [
  {
    name: 'derivative',
    aliases: ['diff'],
    category: 'Calculus',
    summary: "f'(x): the derivative of f at a point (numerical)",
    details:
      'f is an expression in x such as "x^3 - 2x", or a function name such as sin. Quote it so the shell leaves it alone. Calculus results are numerical approximations: results are rounded to the digits each method can be trusted to: roots 14 significant digits, integrals 12, derivatives 10, limits to the digits the extrapolation agrees on, and the location of a maximum or minimum (--at) 8.',
    params: [FX, num('x'), optional(num('h'))],
    stdin: 'none',
    examples: [
      ['calc derivative "x^3" 2', '12'],
      ['calc derivative sin 0', '1'],
    ],
    run: ({ args: [fx, x, h], ctx }) => significant(derivative(compileFunction(fx as string, ctx), n(x), h as number | undefined), 10),
  },
  {
    name: 'integrate',
    aliases: ['integral'],
    category: 'Calculus',
    summary: 'Definite integral of f from a to b (adaptive Simpson)',
    params: [FX, num('a'), num('b'), optional(count('intervals'))],
    stdin: 'none',
    examples: [
      ['calc integrate "x^2" 0 3', '9'],
      ['calc integrate "sin(x)" 0 pi', '2'],
    ],
    run: ({ args: [fx, a, b, m], ctx }) =>
      significant(integrate(compileFunction(fx as string, ctx), n(a), n(b), m as number | undefined), 12),
  },
  {
    name: 'root',
    aliases: ['solve'],
    category: 'Calculus',
    summary: 'A root of f (where f(x) = 0), from a starting guess or within a range [a, b]',
    params: [FX, num('guess'), optional(num('b'))],
    stdin: 'none',
    examples: [
      ['calc root "x^2 - 2" 1', '1.4142135623731'],
      ['calc root "cos(x) - x" 0 1', '0.73908513321516'],
    ],
    run: ({ args: [fx, a, b], ctx }) => significant(findRoot(compileFunction(fx as string, ctx), n(a), b as number | undefined), 14),
  },
  {
    name: 'limit',
    category: 'Calculus',
    summary: 'Limit of f as x approaches a, from both sides (or left/right)',
    params: [FX, num('a'), optional(text('side', { choices: ['left', 'right'] }))],
    stdin: 'none',
    examples: [
      ['calc limit "sin(x)/x" 0', '1'],
      ['calc limit "(x^2 - 4)/(x - 2)" 2', '4'],
    ],
    run: ({ args: [fx, a, side], ctx }) => limit(compileFunction(fx as string, ctx), n(a), side as string | undefined),
  },
  {
    name: 'maximize',
    aliases: ['max-of'],
    category: 'Calculus',
    summary: 'Largest value of f on [a, b]; --at prints where it occurs',
    params: [FX, num('a'), num('b')],
    flags: [AT],
    stdin: 'none',
    examples: [
      ['calc maximize "4 - (x - 1)^2" -5 5', '4'],
      ['calc maximize --at "4 - (x - 1)^2" -5 5', '1'],
    ],
    run: ({ args: [fx, a, b], flags, ctx }) => {
      const r = optimize(compileFunction(fx as string, ctx), n(a), n(b), 1);
      return flags.has('at') ? significant(r.x, 8) : r.value;
    },
  },
  {
    name: 'minimize',
    aliases: ['min-of'],
    category: 'Calculus',
    summary: 'Smallest value of f on [a, b]; --at prints where it occurs',
    params: [FX, num('a'), num('b')],
    flags: [AT],
    stdin: 'none',
    examples: [
      ['calc minimize "x^2 - 4x" 0 5', '-4'],
      ['calc minimize --at "x^2 - 4x" 0 5', '2'],
    ],
    run: ({ args: [fx, a, b], flags, ctx }) => {
      const r = optimize(compileFunction(fx as string, ctx), n(a), n(b), -1);
      return flags.has('at') ? significant(r.x, 8) : r.value;
    },
  },
];

// ---------------------------------------------------------------- random

const INTEGER = { name: 'integer', aliases: ['int'], summary: 'Integers only (min and max inclusive)' };

function range(min: unknown, max: unknown, integer: boolean): [number, number] {
  const lo = min === undefined ? 0 : n(min);
  const hi = max === undefined ? (integer ? 100 : 1) : n(max);
  if (min !== undefined && max === undefined) throw usageError('Give both min and max, or neither');
  if (lo > hi) throw usageError(`min (${lo}) is greater than max (${hi})`);
  return integer ? [Math.ceil(lo), Math.floor(hi)] : [lo, hi];
}

export const random: Operation[] = [
  {
    name: 'random',
    aliases: ['rand'],
    category: 'Random',
    summary: 'A random number in [min, max) — default [0, 1) — or an integer in [min, max] with --int',
    details: 'Use --seed <value> for reproducible output. Without --seed, numbers come from the operating system’s random source.',
    params: [optional(num('min')), optional(num('max'))],
    flags: [INTEGER],
    stdin: 'none',
    examples: [
      ['calc --seed 42 random', '0.381550767778781'],
      ['calc --seed 42 random --int 1 6', '2'],
    ],
    run: ({ args: [min, max], flags, ctx }) => {
      const integer = flags.has('integer');
      const [lo, hi] = range(min, max, integer);
      if (integer) {
        if (lo > hi) throw usageError('There is no integer between min and max');
        return ctx.random.int(lo, hi);
      }
      return lo + ctx.random.float() * (hi - lo);
    },
  },
  {
    name: 'randomint',
    aliases: ['randint', 'dice'],
    category: 'Random',
    summary: 'A random integer in [min, max], both inclusive',
    params: [num('min'), num('max')],
    stdin: 'none',
    examples: [['calc --seed 42 randomint 1 6', '2']],
    run: ({ args: [min, max], ctx }) => {
      const [lo, hi] = range(min, max, true);
      if (lo > hi) throw usageError('There is no integer between min and max');
      return ctx.random.int(lo, hi);
    },
  },
  {
    name: 'randomlist',
    category: 'Random',
    summary: 'A list of count random numbers in [min, max) (default [0, 1)); --int for integers',
    params: [count('count'), optional(num('min')), optional(num('max'))],
    flags: [INTEGER],
    stdin: 'none',
    examples: [['calc --seed 7 randomlist 3 1 100 --int', '21, 17, 85']],
    run: ({ args: [c, min, max], flags, ctx }) => {
      if (n(c) > Limits.listLength) throw limitError(`The list is limited to ${Limits.listLength.toLocaleString('en-US')} items`);
      const integer = flags.has('integer');
      const [lo, hi] = range(min, max, integer);
      if (integer && lo > hi) throw usageError('There is no integer between min and max');
      return Array.from({ length: n(c) }, () => (integer ? ctx.random.int(lo, hi) : lo + ctx.random.float() * (hi - lo)));
    },
  },
];

// ---------------------------------------------------------------- expressions

export const expressions: Operation[] = [
  {
    name: 'eval',
    aliases: ['calc', 'expr'],
    category: 'Expressions',
    summary: 'Evaluate an expression. Usually not needed: calc "2 + 2" does the same',
    details:
      "Arguments are joined with spaces, so calc eval 2 + 3 works — but quote anything with *, (, ), < or > so the shell doesn't interpret it. Run 'calc help expressions' for the syntax.",
    params: [{ name: 'expression', kind: 'text', variadic: true }],
    stdin: 'none',
    examples: [
      ['calc eval "2 + 3 * 4"', '14'],
      ['calc "r = 3; pi * r^2"', '28.2743338823081'],
      ['calc "2^10 > 1000"', 'true'],
    ],
    run: ({ args: [parts], ctx }) => evaluate((parts as string[]).join(' '), ctx),
  },
];

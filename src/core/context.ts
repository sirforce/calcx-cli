import { SystemRandom, type Random } from './random.js';

export type AngleUnit = 'rad' | 'deg';

/** Settings and state shared by operations and expressions during one calc run (or REPL session). */
export interface Context {
  /** Unit for trigonometric inputs and inverse-trig outputs. */
  angle: AngleUnit;
  random: Random;
  /** User variables (REPL, multi-statement expressions, scripts), exact integers kept as bigint. Includes `ans`. */
  readonly vars: Map<string, number | bigint>;
}

export const createContext = (overrides: Partial<Context> = {}): Context => ({
  angle: 'rad',
  random: new SystemRandom(),
  vars: new Map(),
  ...overrides,
});

export const toRadians = (x: number, ctx: Pick<Context, 'angle'>): number => (ctx.angle === 'deg' ? (x * Math.PI) / 180 : x);
export const fromRadians = (x: number, ctx: Pick<Context, 'angle'>): number => (ctx.angle === 'deg' ? (x * 180) / Math.PI : x);

/**
 * sin/cos/tan that return exact zeros and ones at multiples of 90° in degree mode, so `calc -d sin 180`
 * prints 0 rather than 1.2246e-16.
 */
export function trig(fn: 'sin' | 'cos' | 'tan', x: number, ctx: Pick<Context, 'angle'>): number {
  if (ctx.angle === 'deg' && Number.isFinite(x) && x % 90 === 0) {
    const quarter = (((x / 90) % 4) + 4) % 4;
    const sin = [0, 1, 0, -1][quarter];
    const cos = [1, 0, -1, 0][quarter];
    if (fn === 'sin') return sin;
    if (fn === 'cos') return cos;
    if (cos === 0) return NaN; // tan(90°) is undefined
    return sin / cos;
  }
  const r = Math[fn](toRadians(x, ctx));
  // sin(π), cos(π/2), tan(π): the exact answer is 0, but π itself is rounded, leaving ~1e-16 of noise.
  // For inputs ≥ 1 in size, a result that small can only be that noise.
  if (Math.abs(x) >= 1 && Math.abs(r) < 1e-15) return 0;
  return r;
}

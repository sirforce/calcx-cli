import { calcError, usageError } from '../core/errors.js';
import { num, nums, optional } from './params.js';
import type { Operation } from './types.js';

const n = (v: unknown): number => v as number;

/** (1 + r)^periods − 1, accurate even for tiny rates (where the naive form loses digits). */
const growth = (rate: number, periods: number): number => Math.expm1(periods * Math.log1p(rate));

function npv(rate: number, flows: number[]): number {
  if (rate <= -1) throw usageError('The rate must be greater than −1 (−100%)');
  return flows.reduce((sum, cf, t) => sum + cf / Math.pow(1 + rate, t), 0);
}

/** IRR by Newton's method with a bisection fallback; finds the rate in (−99.99%, 10^6%) where NPV = 0. */
function irr(flows: number[]): number {
  if (!flows.some((f) => f > 0) || !flows.some((f) => f < 0)) {
    throw calcError('IRR needs at least one negative and one positive cash flow');
  }
  const f = (r: number): number => npv(r, flows);
  const df = (r: number): number => flows.reduce((s, cf, t) => s - (t * cf) / Math.pow(1 + r, t + 1), 0);
  let r = 0.1;
  for (let i = 0; i < 100; i++) {
    const fr = f(r);
    const d = df(r);
    if (!Number.isFinite(fr) || d === 0) break;
    const next = r - fr / d;
    if (next <= -1 || !Number.isFinite(next)) break;
    if (Math.abs(next - r) < 1e-12) return next;
    r = next;
  }
  // Bisection over a bracket where NPV changes sign.
  let lo = -0.9999;
  let hi = 1;
  while (Math.sign(f(lo)) === Math.sign(f(hi)) && hi < 1e4) hi *= 2;
  if (Math.sign(f(lo)) === Math.sign(f(hi))) throw calcError("IRR didn't converge for these cash flows");
  for (let i = 0; i < 200; i++) {
    const mid = (lo + hi) / 2;
    if (Math.sign(f(mid)) === Math.sign(f(lo))) lo = mid;
    else hi = mid;
  }
  return (lo + hi) / 2;
}

const RATES = 'Rates are fractions per period: 0.05 is 5%, and a monthly rate from 6.5% a year is 0.065/12.';

export const finance: Operation[] = [
  {
    name: 'fv',
    category: 'Finance',
    summary: 'Future value of a present amount (plus an optional payment each period)',
    details: `fv = pv·(1+r)^n + pmt·((1+r)^n − 1)/r, with payments at the end of each period. ${RATES}`,
    params: [num('pv'), num('rate'), num('periods'), optional(num('payment'))],
    stdin: 'none',
    examples: [
      ['calc fv 1000 0.05 10', '1628.89462677744'],
      ['calc fv 0 0.07/12 360 500 -p 2', '609985.50'],
    ],
    run: ({ args: [pv, r, t, pmt] }) => {
      const g = growth(n(r), n(t));
      const annuity = pmt === undefined ? 0 : n(r) === 0 ? n(pmt) * n(t) : (n(pmt) * g) / n(r);
      return n(pv) * (1 + g) + annuity;
    },
  },
  {
    name: 'pv',
    category: 'Finance',
    summary: 'Present value of a future amount (discounting)',
    details: RATES,
    params: [num('fv'), num('rate'), num('periods')],
    stdin: 'none',
    examples: [['calc pv 1000 0.05 10 -p 2', '613.91']],
    run: ({ args: [fv, r, t] }) => n(fv) / (1 + growth(n(r), n(t))),
  },
  {
    name: 'pmt',
    aliases: ['payment'],
    category: 'Finance',
    summary: 'Payment per period that repays a loan',
    details: `Payments at the end of each period. ${RATES}`,
    params: [num('principal'), num('rate'), num('periods')],
    stdin: 'none',
    examples: [['calc pmt 250000 0.065/12 360 -p 2', '1580.17']],
    run: ({ args: [p, r, t] }) => {
      if (n(t) <= 0) throw usageError('The number of periods must be positive');
      if (n(r) === 0) return n(p) / n(t);
      const g = growth(n(r), n(t));
      return (n(p) * n(r) * (1 + g)) / g;
    },
  },
  {
    name: 'compound',
    category: 'Finance',
    summary: 'Amount after compound interest at an annual rate, compounded k times a year (default 1)',
    params: [num('principal'), num('annualRate'), num('years'), optional(num('timesPerYear'))],
    stdin: 'none',
    examples: [['calc compound 1000 0.05 10 12 -p 2', '1647.01']],
    run: ({ args: [p, r, years, k = 1] }) => {
      if (n(k) <= 0) throw usageError('Compounding frequency must be positive');
      return n(p) * (1 + growth(n(r) / n(k), n(k) * n(years)));
    },
  },
  {
    name: 'apr',
    category: 'Finance',
    summary: 'Nominal annual rate from a periodic rate: rate × periods per year',
    params: [num('periodicRate'), num('periodsPerYear')],
    stdin: 'none',
    examples: [['calc apr 0.005 12', '0.06']],
    run: ({ args: [r, k] }) => n(r) * n(k),
  },
  {
    name: 'apy',
    aliases: ['ear'],
    category: 'Finance',
    summary: 'Effective annual yield of a nominal rate compounded k times a year',
    params: [num('apr'), num('timesPerYear')],
    stdin: 'none',
    examples: [['calc apy 0.06 12', '0.0616778118644996']],
    run: ({ args: [apr, k] }) => {
      if (n(k) <= 0) throw usageError('Compounding frequency must be positive');
      return growth(n(apr) / n(k), n(k));
    },
  },
  {
    name: 'roi',
    category: 'Finance',
    summary: 'Return on investment, in percent',
    params: [num('cost'), num('finalValue')],
    stdin: 'none',
    examples: [['calc roi 1000 1500', '50']],
    run: ({ args: [cost, final] }) => {
      if (n(cost) === 0) throw calcError('The cost cannot be zero');
      return ((n(final) - n(cost)) / Math.abs(n(cost))) * 100;
    },
  },
  {
    name: 'cagr',
    category: 'Finance',
    summary: 'Compound annual growth rate (a fraction, like the other rates)',
    params: [num('start'), num('end'), num('years')],
    stdin: 'none',
    examples: [['calc cagr 10000 19500 5', '0.142896551411561']],
    run: ({ args: [a, b, years] }) => {
      if (n(a) <= 0 || n(b) < 0) throw calcError('CAGR needs a positive start value and a non-negative end value');
      if (n(years) <= 0) throw usageError('The number of years must be positive');
      return Math.pow(n(b) / n(a), 1 / n(years)) - 1;
    },
  },
  {
    name: 'npv',
    category: 'Finance',
    summary: 'Net present value of cash flows; the first flow is at time 0 (not discounted)',
    details: "Unlike Excel's NPV(), the first cash flow is at time 0 — usually the (negative) investment.",
    params: [num('rate'), nums('cashflow')],
    stdin: 'none',
    examples: [['calc npv 0.1 -1000 300 400 500 -p 2', '-21.04']],
    run: ({ args: [r, flows] }) => npv(n(r), flows as number[]),
  },
  {
    name: 'irr',
    category: 'Finance',
    summary: 'Internal rate of return: the rate at which the NPV of the cash flows is 0',
    params: [nums('cashflow', 2)],
    stdin: 'list',
    examples: [['calc irr -1000 300 400 500', '0.0889633946933499']],
    run: ({ args: [flows] }) => irr(flows as number[]),
  },
];

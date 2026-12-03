import { calcError, usageError } from '../core/errors.js';
import { record, type Value } from '../core/value.js';
import { getFunction } from '../expr/functions.js';
import { num, nums, optional, count } from './params.js';
import type { Operation, Param } from './types.js';

const list = (args: readonly unknown[], i = 0): number[] => args[i] as number[];

const fold = (xs: number[], f: (acc: number, x: number) => number): number => xs.slice(1).reduce(f, xs[0]);

// ---------------------------------------------------------------- arithmetic

export const arithmetic: Operation[] = [
  {
    name: 'add',
    aliases: ['sum', 'plus'],
    category: 'Arithmetic',
    summary: 'Add numbers',
    params: [nums('x')],
    stdin: 'list',
    examples: [
      ['calc add 5 3 10', '18'],
      ['seq 100 | calc sum', '5050'],
    ],
    run: ({ args }) => accurateSum(list(args)),
  },
  {
    name: 'subtract',
    aliases: ['sub', 'minus'],
    category: 'Arithmetic',
    summary: 'Subtract the rest from the first number',
    params: [nums('x', 2)],
    stdin: 'list',
    examples: [['calc subtract 10 4 2', '4']],
    run: ({ args }) => fold(list(args), (a, x) => a - x),
  },
  {
    name: 'multiply',
    aliases: ['mul', 'product', 'times'],
    category: 'Arithmetic',
    summary: 'Multiply numbers',
    params: [nums('x')],
    stdin: 'list',
    examples: [['calc multiply 6 7 2', '84']],
    run: ({ args }) => list(args).reduce((p, x) => p * x, 1),
  },
  {
    name: 'divide',
    aliases: ['div'],
    category: 'Arithmetic',
    summary: 'Divide the first number by each of the rest in turn',
    params: [nums('x', 2)],
    stdin: 'list',
    examples: [['calc divide 20 4 2', '2.5']],
    run: ({ args }) =>
      fold(list(args), (a, x) => {
        if (x === 0) throw calcError('Division by zero');
        return a / x;
      }),
  },
  {
    name: 'idiv',
    category: 'Arithmetic',
    summary: 'Integer (floor) division: how many whole times b fits into a',
    params: [num('a'), num('b')],
    stdin: 'none',
    examples: [
      ['calc idiv 17 5', '3'],
      ['calc idiv -17 5', '-4'],
    ],
    run: ({ args: [a, b] }) => {
      if (b === 0) throw calcError('Division by zero');
      return Math.floor((a as number) / (b as number));
    },
  },
  {
    name: 'pow',
    aliases: ['power'],
    category: 'Arithmetic',
    summary: 'Raise to a power; with more numbers, left to right: pow 2 3 2 = (2³)² = 64',
    params: [nums('x', 2)],
    stdin: 'none',
    examples: [
      ['calc pow 2 10', '1024'],
      ['calc pow 2 3 2', '64'],
    ],
    run: ({ args }) => fold(list(args), (a, x) => Math.pow(a, x)),
  },
  {
    name: 'max',
    category: 'Arithmetic',
    summary: 'Largest number',
    params: [nums('x')],
    stdin: 'list',
    examples: [['calc max 1 5 3 9 2', '9']],
    run: ({ args }) => list(args).reduce((m, x) => (x > m ? x : m), -Infinity),
  },
  {
    name: 'min',
    category: 'Arithmetic',
    summary: 'Smallest number',
    params: [nums('x')],
    stdin: 'list',
    examples: [['calc min 1 5 3 9 2', '1']],
    run: ({ args }) => list(args).reduce((m, x) => (x < m ? x : m), Infinity),
  },
  {
    name: 'mod',
    category: 'Arithmetic',
    summary: 'Euclidean remainder: always between 0 and |m|, even for negative a',
    params: [num('a'), num('m')],
    stdin: 'none',
    examples: [
      ['calc mod 10 3', '1'],
      ['calc mod -7 3', '2'],
    ],
    run: ({ args: [a, m] }) => {
      if (m === 0) throw calcError('The modulus cannot be zero');
      const r = (a as number) % (m as number);
      return r < 0 ? r + Math.abs(m as number) : r;
    },
  },
];

// ---------------------------------------------------------------- math functions

/** Unary and small-arity math functions, shared with the expression language. */
const MATH: ReadonlyArray<readonly [name: string, params: Param[], example: string, output: string]> = [
  ['sqrt', [num('x')], 'calc sqrt 16', '4'],
  ['cbrt', [num('x')], 'calc cbrt 27', '3'],
  ['nthroot', [num('x'), num('n')], 'calc nthroot 32 5', '2'],
  ['abs', [num('x')], 'calc abs -5', '5'],
  ['sign', [num('x')], 'calc sign -3.2', '-1'],
  ['exp', [num('x')], 'calc exp 1', '2.71828182845905'],
  ['ln', [num('x')], 'calc ln 10', '2.30258509299405'],
  ['log', [num('x'), optional(num('base'))], 'calc log 8 2', '3'],
  ['log2', [num('x')], 'calc log2 1024', '10'],
  ['log10', [num('x')], 'calc log10 1000', '3'],
  ['sin', [num('angle')], 'calc --degrees sin 30', '0.5'],
  ['cos', [num('angle')], 'calc cos pi', '-1'],
  ['tan', [num('angle')], 'calc -d tan 45', '1'],
  ['asin', [num('x')], 'calc -d asin 1', '90'],
  ['acos', [num('x')], 'calc acos -1', '3.14159265358979'],
  ['atan', [num('x')], 'calc -d atan 1', '45'],
  ['atan2', [num('y'), num('x')], 'calc -d atan2 1 -1', '135'],
  ['sinh', [num('x')], 'calc sinh 1', '1.1752011936438'],
  ['cosh', [num('x')], 'calc cosh 0', '1'],
  ['tanh', [num('x')], 'calc tanh 1', '0.761594155955765'],
  ['asinh', [num('x')], 'calc asinh 1', '0.881373587019543'],
  ['acosh', [num('x')], 'calc acosh 2', '1.31695789692482'],
  ['atanh', [num('x')], 'calc atanh 0.5', '0.549306144334055'],
  ['deg', [num('radians')], 'calc deg pi', '180'],
  ['rad', [num('degrees')], 'calc rad 180', '3.14159265358979'],
  ['floor', [num('x')], 'calc floor 4.7', '4'],
  ['ceil', [num('x')], 'calc ceil 4.2', '5'],
  ['trunc', [num('x')], 'calc trunc -4.7', '-4'],
  ['round', [num('x'), optional(count('digits'))], 'calc round 2.675 2', '2.68'],
  ['hypot', [nums('x')], 'calc hypot 3 4', '5'],
  ['clamp', [num('x'), num('lo'), num('hi')], 'calc clamp 15 0 10', '10'],
];

export const mathFunctions: Operation[] = MATH.map(([name, params, example, output]): Operation => {
  const def = getFunction(name === 'nthroot' ? 'root' : name)!;
  const single = params.length === 1 && !params[0].variadic;
  return {
    name,
    category: 'Math functions',
    summary:
      def.summary +
      (['sin', 'cos', 'tan'].includes(name)
        ? ' (radians; --degrees for degrees)'
        : ['asin', 'acos', 'atan', 'atan2'].includes(name)
          ? ' (in radians; --degrees for degrees)'
          : ''),
    params,
    stdin: single ? 'each' : params.some((p) => p.variadic) ? 'list' : 'none',
    examples: [[example, output]],
    run: ({ args, ctx }) => {
      const numbers = args.flatMap((a) => (a === undefined ? [] : Array.isArray(a) ? (a as number[]) : [Number(a)]));
      return def.fn(numbers, ctx) as number;
    },
  };
});

// ---------------------------------------------------------------- statistics

const sorted = (xs: number[]): number[] => [...xs].sort((a, b) => a - b);

/** Kahan–Babuška summation: accurate sums for long lists of values (e.g. from a file). */
export function accurateSum(xs: readonly number[]): number {
  let sum = 0;
  let c = 0;
  for (const x of xs) {
    const t = sum + x;
    c += Math.abs(sum) >= Math.abs(x) ? sum - t + x : x - t + sum;
    sum = t;
  }
  return sum + c;
}

const mean = (xs: number[]): number => accurateSum(xs) / xs.length;

function median(xs: number[]): number {
  const s = sorted(xs);
  const mid = s.length >> 1;
  return s.length % 2 ? s[mid] : (s[mid - 1] + s[mid]) / 2;
}

function variance(xs: number[], sample: boolean): number {
  if (sample && xs.length < 2) throw usageError('The sample variance needs at least 2 values');
  const m = mean(xs);
  return accurateSum(xs.map((x) => (x - m) ** 2)) / (xs.length - (sample ? 1 : 0));
}

/** Linear-interpolation percentile (the same as Excel PERCENTILE.INC, NumPy's default and R type 7). */
function percentile(xs: number[], p: number): number {
  if (p < 0 || p > 100) throw usageError(`The percentile must be between 0 and 100, got ${p}`);
  const s = sorted(xs);
  const h = ((s.length - 1) * p) / 100;
  const lo = Math.floor(h);
  return lo + 1 < s.length ? s[lo] + (h - lo) * (s[lo + 1] - s[lo]) : s[lo];
}

const SAMPLE = { name: 'sample', summary: 'Sample statistics (divide by n − 1) instead of population (n)' };

export const statistics: Operation[] = [
  {
    name: 'mean',
    aliases: ['avg', 'average'],
    category: 'Statistics',
    summary: 'Arithmetic mean',
    params: [nums('x')],
    stdin: 'list',
    examples: [['calc mean 2 4 6 8', '5']],
    run: ({ args }) => mean(list(args)),
  },
  {
    name: 'median',
    category: 'Statistics',
    summary: 'Middle value (the mean of the two middle values for an even count)',
    params: [nums('x')],
    stdin: 'list',
    examples: [['calc median 3 1 4 1 5', '3']],
    run: ({ args }) => median(list(args)),
  },
  {
    name: 'mode',
    category: 'Statistics',
    summary: 'Most frequent value(s), in ascending order',
    params: [nums('x')],
    stdin: 'list',
    examples: [
      ['calc mode 1 2 2 3', '2'],
      ['calc mode 1 1 2 2 3', '1, 2'],
    ],
    run: ({ args }) => {
      const freq = new Map<number, number>();
      for (const x of list(args)) freq.set(x, (freq.get(x) ?? 0) + 1);
      const top = Math.max(...freq.values());
      return sorted([...freq].filter(([, f]) => f === top).map(([x]) => x));
    },
  },
  {
    name: 'stddev',
    aliases: ['sd'],
    category: 'Statistics',
    summary: 'Standard deviation (population; --sample for sample)',
    params: [nums('x')],
    flags: [SAMPLE],
    stdin: 'list',
    examples: [
      ['calc stddev 2 4 4 4 5 5 7 9', '2'],
      ['calc stddev --sample 2 4 4 4 5 5 7 9', '2.1380899352994'],
    ],
    run: ({ args, flags }) => Math.sqrt(variance(list(args), flags.has('sample'))),
  },
  {
    name: 'variance',
    aliases: ['var'],
    category: 'Statistics',
    summary: 'Variance (population; --sample for sample)',
    params: [nums('x')],
    flags: [SAMPLE],
    stdin: 'list',
    examples: [['calc variance 2 4 4 4 5 5 7 9', '4']],
    run: ({ args, flags }) => variance(list(args), flags.has('sample')),
  },
  {
    name: 'range',
    category: 'Statistics',
    summary: 'Largest minus smallest',
    params: [nums('x')],
    stdin: 'list',
    examples: [['calc range 1 5 3', '4']],
    run: ({ args }) => {
      const xs = list(args);
      return Math.max(...xs) - Math.min(...xs);
    },
  },
  {
    name: 'count',
    category: 'Statistics',
    summary: 'How many numbers there are (handy with piped input)',
    params: [nums('x')],
    stdin: 'list',
    examples: [['seq 5 12 | calc count', '8']],
    run: ({ args }) => list(args).length,
  },
  {
    name: 'geomean',
    category: 'Statistics',
    summary: 'Geometric mean of positive numbers (average growth rate)',
    params: [nums('x')],
    stdin: 'list',
    examples: [['calc geomean 1.1 1.2 0.9', '1.05910450059782']],
    run: ({ args }) => {
      const xs = list(args);
      if (xs.some((x) => x <= 0)) throw calcError('The geometric mean needs positive numbers');
      return Math.exp(accurateSum(xs.map(Math.log)) / xs.length);
    },
  },
  {
    name: 'percentile',
    aliases: ['quantile'],
    category: 'Statistics',
    summary: 'The pth percentile (0–100), interpolated like Excel PERCENTILE.INC',
    params: [num('p'), nums('x')],
    stdin: 'list',
    examples: [['calc percentile 90 1 2 3 4 5 6 7 8 9 10', '9.1']],
    run: ({ args }) => percentile(args[1] as number[], args[0] as number),
  },
  {
    name: 'stats',
    aliases: ['summary', 'describe'],
    category: 'Statistics',
    summary: 'Summary statistics: count, sum, min, quartiles, max, mean, standard deviation',
    params: [nums('x')],
    flags: [SAMPLE],
    stdin: 'list',
    examples: [
      [
        'calc stats 1 2 3 4',
        'count   4\nsum     10\nmin     1\nq1      1.75\nmedian  2.5\nq3      3.25\nmax     4\nmean    2.5\nstddev  1.11803398874989',
      ],
      [
        'calc stats -o json 1 2 3 4',
        '{"result":{"count":4,"sum":10,"min":1,"q1":1.75,"median":2.5,"q3":3.25,"max":4,"mean":2.5,"stddev":1.11803398874989}}',
      ],
    ],
    run: ({ args, flags }): Value => {
      const xs = list(args);
      const sample = flags.has('sample') && xs.length > 1;
      return record([
        ['count', xs.length],
        ['sum', accurateSum(xs)],
        ['min', Math.min(...xs)],
        ['q1', percentile(xs, 25)],
        ['median', median(xs)],
        ['q3', percentile(xs, 75)],
        ['max', Math.max(...xs)],
        ['mean', mean(xs)],
        ['stddev', Math.sqrt(variance(xs, sample))],
      ]);
    },
  },
];

// ---------------------------------------------------------------- percentages

const nonZero = (x: number, message: string): number => {
  if (x === 0) throw calcError(message);
  return x;
};

export const percentages: Operation[] = [
  {
    name: 'percent',
    category: 'Percentages',
    summary: 'What percent part is of total',
    params: [num('part'), num('total')],
    stdin: 'none',
    examples: [['calc percent 25 200', '12.5']],
    run: ({ args: [part, total] }) => ((part as number) / nonZero(total as number, 'The total cannot be zero')) * 100,
  },
  {
    name: 'percentof',
    category: 'Percentages',
    summary: 'p percent of x',
    params: [num('p'), num('x')],
    stdin: 'none',
    examples: [['calc percentof 15 80', '12']],
    run: ({ args: [p, x] }) => ((p as number) / 100) * (x as number),
  },
  {
    name: 'percentchange',
    aliases: ['percentincrease', 'pctchange'],
    category: 'Percentages',
    summary: 'Percent change from old to new (negative for a decrease)',
    params: [num('old'), num('new')],
    stdin: 'none',
    examples: [
      ['calc percentchange 80 100', '25'],
      ['calc percentchange 100 80', '-20'],
    ],
    run: ({ args: [a, b] }) => (((b as number) - (a as number)) / Math.abs(nonZero(a as number, 'The old value cannot be zero'))) * 100,
  },
  {
    name: 'addpercent',
    category: 'Percentages',
    summary: 'x increased by p percent (add tax, markup…)',
    params: [num('x'), num('p')],
    stdin: 'none',
    examples: [['calc addpercent 100 8.25', '108.25']],
    run: ({ args: [x, p] }) => (x as number) * (1 + (p as number) / 100),
  },
  {
    name: 'subtractpercent',
    aliases: ['discount'],
    category: 'Percentages',
    summary: 'x decreased by p percent (discounts…)',
    params: [num('x'), num('p')],
    stdin: 'none',
    examples: [['calc subtractpercent 80 25', '60']],
    run: ({ args: [x, p] }) => (x as number) * (1 - (p as number) / 100),
  },
  {
    name: 'reversepercent',
    category: 'Percentages',
    summary: 'The original value before p percent was added (remove tax)',
    params: [num('total'), num('p')],
    stdin: 'none',
    examples: [['calc reversepercent 108.25 8.25', '100']],
    run: ({ args: [t, p] }) => (t as number) / nonZero(1 + (p as number) / 100, 'p cannot be −100'),
  },
];

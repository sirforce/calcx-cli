import { mkdtempSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { complete, completionScript } from '../src/cli/completion.js';
import { parseArgs } from '../src/cli/args.js';
import { calc, value } from './helpers.js';
import { OPERATIONS } from '../src/ops/index.js';

const dir = mkdtempSync(join(tmpdir(), 'calc-cli-'));
const file = (name: string, content: string): string => {
  const path = join(dir, name);
  writeFileSync(path, content);
  return path;
};

describe('modes', () => {
  it('evaluates an expression given as one argument or several', async () => {
    expect(await value('"2 * (3 + 4)"')).toBe('14');
    expect(await value(['2', '+', '2'])).toBe('4');
    expect(await value(['pi', '/', '2'])).toBe('1.5707963267949');
  });

  it('runs operations, with negative numbers and expressions as arguments', async () => {
    expect(await value('add -5 3')).toBe('-2');
    expect(await value('sin -pi')).toBe('0');
    expect(await value('pmt 250000 0.065/12 30*12 -p 2')).toBe('1580.17');
    expect(await value('max -1 -2 -.5')).toBe('-0.5');
  });

  it('accepts operation names case-insensitively, and aliases', async () => {
    expect(await value('SQRT 16')).toBe('4');
    expect(await value('avg 1 2 3')).toBe('2');
    expect(await value('choose 5 2')).toBe('10');
  });

  it('lists from stdin for list operations', async () => {
    expect(await value('sum', { stdin: '1 2 3\n4\n' })).toBe('10');
    expect(await value('mean', { stdin: '1,2,3\n' })).toBe('2');
    expect(await value('percentile 50', { stdin: '1 2 3 4 5' })).toBe('3');
  });

  it('runs single-number operations once per number from stdin', async () => {
    expect(await value('sqrt', { stdin: '4\n9\n16\n' })).toBe('2\n3\n4');
    expect(await value('tohex', { stdin: '255 4096' })).toBe('FF\n1000');
  });

  it("puts each piped number where '-' is", async () => {
    expect(await value('convert - F C', { stdin: '32\n212\n' })).toBe('0\n100');
    expect(await value('pow - 2', { stdin: '3 4' })).toBe('9\n16');
  });

  it("explains '-' without piped input", async () => {
    const r = await calc('pow - 2');
    expect(r.code).toBe(2);
    expect(r.err).toMatch(/nothing is piped/);
  });

  it('evaluates piped lines as a script, keeping variables and ans', async () => {
    const r = await calc([], { stdin: '# comment\nx = 3\n\nx^2\nans + 1\nsqrt 16\nfib --sequence 4\n' });
    expect(r.out).toBe('9\n10\n4\n0\n1\n1\n2\n3\n');
    expect(r.code).toBe(0);
  });

  it('reports the failing line of a script and keeps going', async () => {
    const r = await calc([], { stdin: '1+1\n1/0\nnope\n3*3\n' });
    expect(r.out).toBe('2\n9\n');
    expect(r.err).toMatch(/stdin, line 2: Division by zero/);
    expect(r.err).toMatch(/stdin, line 3: Unknown name 'nope'/);
    expect(r.code).toBe(1); // the first failure's code
  });

  it('runs a script file with --file', async () => {
    const path = file('script.calc', 'r = 2\npi * r^2\n');
    expect(await value(['-f', path])).toBe('12.5663706143592');
  });

  it('refuses global options inside scripts', async () => {
    const r = await calc([], { stdin: 'sqrt 2 -p 2\n' });
    expect(r.err).toMatch(/Global options/);
  });

  it('reads numbers from a file with --input', async () => {
    const csv = file('data.csv', 'name,price\nA,1.50\nB,2.50\n"C, Inc",3\n');
    expect(await value(['sum', '-i', csv, '--column', 'price'])).toBe('7');
    expect(await value(['batch', 'mean', csv, '--column', '2'])).toBe('2.33333333333333');
  });
});

describe('output', () => {
  it('auto: text on a terminal, raw when piped', async () => {
    expect(await value('primes 10', { tty: true })).toBe('2, 3, 5, 7');
    expect(await value('primes 10')).toBe('2\n3\n5\n7');
    expect(await value('midpoint 0 0 2 4', { tty: true })).toBe('(1, 2)');
    expect(await value('midpoint 0 0 2 4')).toBe('1 2');
  });

  it('json, with big integers as strings', async () => {
    expect(await value('-o json factorial 25')).toBe('{"result":"15511210043330985984000000"}');
    expect(await value('-o json factorial 5')).toBe('{"result":120}');
    expect(await value('-o json primes 7')).toBe('{"result":[2,3,5,7]}');
    expect(await value('-o json isprime 7')).toBe('{"result":true}');
  });

  it('json reports errors on stdout too, keeping one document per input', async () => {
    const r = await calc(['-o', 'json'], { stdin: '1\n1/0\n2\n' });
    expect(r.out).toBe('{"result":1}\n{"error":"stdin, line 2: Division by zero","exitCode":1}\n{"result":2}\n');
  });

  it('prints nothing for an empty list in raw mode', async () => {
    expect((await calc('primes 1')).out).toBe('');
  });

  it('formats numbers', async () => {
    expect(await value('0.1 + 0.2')).toBe('0.3');
    expect(await value('--full-precision 0.1 + 0.2')).toBe('0.30000000000000004');
    expect(await value('-p 2 2/3')).toBe('0.67');
    expect(await value('-p 2 1')).toBe('1.00');
    expect(await value('--group 1234567.891')).toBe('1,234,567.891');
    expect(await value('--hex 255')).toBe('0xFF');
    expect(await value('--bin 10')).toBe('0b1010');
    expect(await value('--base 36 1295')).toBe('zz');
    expect(await value('1e21')).toBe('1000000000000000000000');
    expect(await value('2.5e3')).toBe('2500');
    expect(await value('1.5 * 1e21')).toBe('1.5e21');
    expect(await value('1e-7')).toBe('1e-7');
    expect(await value('2^0.5 * 1e30')).toBe('1.4142135623731e30');
  });

  it('takes defaults from the environment', async () => {
    expect(await value('2/3', { env: { CALC_PRECISION: '3' } })).toBe('0.667');
    expect(await value('sin 90', { env: { CALC_ANGLE: 'deg' } })).toBe('1');
    expect(await value('2', { env: { CALC_OUTPUT: 'json' } })).toBe('{"result":2}');
    expect((await calc('1', { env: { CALC_PRECISION: 'x' } })).code).toBe(2);
  });
});

describe('--check', () => {
  it.each([
    ['--check 3 > 2', 0],
    ['--check 3 < 2', 1],
    ['--check isprime 97', 0],
    ['--check isprime 91', 1],
    ['--check 0', 1],
    ['--check 5 - 3', 0],
  ])('%s exits %s and prints nothing', async (args, code) => {
    const r = await calc(args.split(' '));
    expect(r.code).toBe(code);
    expect(r.out).toBe('');
  });

  it('needs a yes/no or numeric result', async () => {
    expect((await calc('--check primes 10')).code).toBe(2);
  });
});

describe('exit codes and errors', () => {
  it.each([
    ['1/0', 1, /Division by zero/],
    ['sqrt -1', 1, /negative/],
    ['nosuchop 1 2', 2, /Unknown operation 'nosuchop'/],
    ['sqroot', 2, /Did you mean:.*sqrt/],
    ['mena 1 2', 2, /Did you mean: mean/],
    ['add', 2, /expected at least 1 argument/],
    ['sqrt 1 2', 2, /expected 1 argument, got 2/],
    ['sqrt abc', 2, /invalid <x> 'abc'/],
    ['--bogus 1', 2, /Unknown option --bogus/],
    ['sqrt --sequence 4', 2, /Unknown option --sequence/],
    ['-p', 2, /needs a value/],
    ['-p 200 1', 2, /0 to 100/],
    ['-o xml 1', 2, /one of auto, text, raw, json/],
    ['convert 1 km kg', 2, /Can't convert length/],
    ['convert 1 km parsec', 2, /Unknown unit 'parsec'/],
    ['seed 5', 2, /--seed/],
    ['factorial 100000', 4, /limited/],
    ['primes 1000000000', 4, /limited/],
    ['randomlist 100000000', 4, /limited/],
    ['--file /nonexistent/x', 3, /File not found/],
    ['sum -i /nonexistent/x', 3, /File not found/],
  ])('calc %s → %s', async (args, code, message) => {
    const r = await calc(args.split(' '));
    expect(r.code).toBe(code);
    expect(r.err).toMatch(message);
    expect(r.out).toBe('');
  });

  it('escapes control characters echoed in errors', async () => {
    const r = await calc(['convert', '1', '\u001b]52;c;aGk=\u0007', 'm']);
    expect(r.err).not.toContain('\u001b');
    expect(r.err).toContain('\\x1b]52');
  });

  it('prefixes every error with calc:', async () => {
    expect((await calc('1/0')).err.startsWith('calc: ')).toBe(true);
  });

  it('reports errors per number when mapping stdin, and keeps going', async () => {
    const r = await calc('sqrt', { stdin: '4 -1 9' });
    expect(r.out).toBe('2\n3\n');
    expect(r.err).toMatch(/sqrt -1: .*negative/);
    expect(r.code).toBe(1);
  });

  it('reports empty input', async () => {
    const r = await calc('sum', { stdin: '\n' });
    expect(r.code).toBe(3);
  });

  it('reports non-numeric input with its location', async () => {
    const r = await calc('sum', { stdin: '1 2\n3 x\n' });
    expect(r.code).toBe(3);
    expect(r.err).toMatch(/'x' at line 2, item 2/);
    expect(await value('sum --skip-invalid', { stdin: '1 2\n3 x\n' })).toBe('6');
  });
});

describe('random', () => {
  it('is reproducible with --seed', async () => {
    const a = await value('--seed 123 randomlist 5');
    expect(await value('--seed 123 randomlist 5')).toBe(a);
    expect(await value('--seed 124 randomlist 5')).not.toBe(a);
  });

  it('stays in range', async () => {
    const xs = (await value('--seed 1 randomlist 2000 1 6 --int')).split('\n').map(Number);
    expect(Math.min(...xs)).toBe(1);
    expect(Math.max(...xs)).toBe(6);
    const fs = (await value('--seed 1 randomlist 2000 -1 1')).split('\n').map(Number);
    expect(fs.every((x) => x >= -1 && x < 1)).toBe(true);
  });

  it('is roughly uniform', async () => {
    const xs = (await value('--seed 9 randomlist 60000 1 6 --int')).split('\n').map(Number);
    for (let face = 1; face <= 6; face++) {
      const share = xs.filter((x) => x === face).length / xs.length;
      expect(share).toBeGreaterThan(0.155);
      expect(share).toBeLessThan(0.178);
    }
  });

  it('works without a seed', async () => {
    const x = Number(await value('random'));
    expect(x >= 0 && x < 1).toBe(true);
  });
});

describe('help, list, units, version', () => {
  it('prints an overview', async () => {
    const out = await value('--help');
    expect(out).toMatch(/^calc \d+\.\d+\.\d+/);
    expect(out).toMatch(/Operations/);
    expect(await value('help')).toBe(out);
  });

  it('prints help for every operation and topic', async () => {
    for (const op of OPERATIONS) {
      const out = await value(['help', op.name]);
      expect(out).toContain(`Usage: calc ${op.name}`);
      expect(await value([op.name, '--help'])).toBe(out);
    }
    for (const topic of ['expressions', 'scripting', 'units', 'options']) expect(await value(['help', topic])).not.toBe('');
  });

  it('fails for unknown help topics', async () => {
    expect((await calc('help nope')).code).toBe(2);
  });

  it('lists operations as text and JSON', async () => {
    expect(await value('list')).toMatch(/Finance\n {2}fv/);
    const ops = JSON.parse(await value('list -o json')) as Array<{ name: string }>;
    expect(ops.length).toBe(OPERATIONS.length);
    expect(await value('list finance')).not.toMatch(/Statistics/);
  });

  it('lists units', async () => {
    expect(await value('units data')).toMatch(/gibibyte\s+GiB/);
    expect(JSON.parse(await value('units -o json')).length).toBeGreaterThan(50);
  });

  it('prints the version', async () => {
    expect(await value('--version')).toMatch(/^calc \d+\.\d+\.\d+$/);
    expect(await value('-V')).toBe(await value('version'));
  });
});

describe('argument parsing', () => {
  it('treats negative numbers and expressions as values', () => {
    const p = parseArgs(['add', '-5', '-.5', '-pi', '-x^2']);
    expect(p.positionals).toEqual(['add', '-5', '-.5', '-pi', '-x^2']);
  });

  it('stops at --', () => {
    const p = parseArgs(['--', '-p', '--help']);
    expect(p.positionals).toEqual(['-p', '--help']);
    expect(p.options.help).toBe(false);
  });

  it('accepts --option=value', () => {
    expect(parseArgs(['--precision=3']).options.precision).toBe(3);
  });

  it('collects unknown long options for the operation', () => {
    expect(parseArgs(['fib', '--sequence', '5']).opFlags).toEqual(['sequence']);
  });
});

describe('completion', () => {
  it.each(['bash', 'zsh', 'fish', 'pwsh'])('prints a %s script', async (shell) => {
    expect(await value(['completion', shell])).toContain('__complete');
    expect(completionScript(shell)).toContain('calc');
  });

  it('rejects unknown shells', async () => {
    expect((await calc('completion tcsh')).code).toBe(2);
  });

  it('completes operations, commands, options, units and choices', () => {
    expect(complete('calc sq')).toContain('sqrt');
    expect(complete('calc ')).toContain('completion');
    expect(complete('calc --out')).toEqual(['--output']);
    expect(complete('calc -o ')).toEqual(['auto', 'text', 'raw', 'json']);
    expect(complete('calc convert 5 Gi')).toContain('GiB');
    expect(complete('calc convert 5 km mi')).toContain('mile');
    expect(complete('calc fib --se')).toEqual(['--sequence', '--seed']);
    expect(complete('calc taylor ')).toEqual(['exp', 'sin', 'cos', 'ln']);
    expect(complete('calc help expr')).toEqual(['expressions']);
    expect(complete('calc completion b')).toEqual(['bash']);
    expect(complete('calc add 1 ')).toEqual([]);
  });

  it('is reachable through __complete', async () => {
    expect(await value(['__complete', 'calc sqr'])).toBe('sqrt');
  });
});

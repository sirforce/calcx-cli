// End-to-end checks of a built calc in real processes: pipes, exit codes, a slow writer, a closed pipe.
//
//   node eng/smoke-test.mjs dist/calc.cjs          (the npm package's executable)
//   node eng/smoke-test.mjs dist/bin/calc          (a standalone binary)
import { spawn, spawnSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';

const target = resolve(process.argv[2] ?? 'dist/calc.cjs');
const [cmd, prefix] = target.endsWith('.cjs') ? [process.execPath, [target]] : [target, []];
const { version } = JSON.parse(readFileSync(new URL('../package.json', import.meta.url), 'utf8'));
let failures = 0;

function check(name, args, { input, code = 0, out, err } = {}) {
  const r = spawnSync(cmd, [...prefix, ...args], { input, encoding: 'utf8', env: { ...process.env, NO_COLOR: '1' } });
  const problems = [];
  if (r.status !== code) problems.push(`exit ${r.status}, expected ${code}`);
  if (out !== undefined && !(out instanceof RegExp ? out.test(r.stdout) : r.stdout === out)) {
    problems.push(`stdout ${JSON.stringify(r.stdout)}`);
  }
  if (err !== undefined && !(err instanceof RegExp ? err.test(r.stderr) : r.stderr === err)) {
    problems.push(`stderr ${JSON.stringify(r.stderr)}`);
  }
  report(name, problems);
}

function report(name, problems) {
  if (problems.length) {
    failures++;
    console.log(`✗ ${name}: ${problems.join('; ')}`);
  } else console.log(`✓ ${name}`);
}

check('version', ['--version'], { out: `calc ${version}\n` });
check('expression', ['2 * (3 + 4)'], { out: '14\n', err: '' });
check('exact integers', ['2^64'], { out: '18446744073709551616\n' });
check('operation', ['convert', '100', 'km', 'mi'], { out: '62.1371192237334\n' });
check('stdin list', ['sum'], { input: '1 2 3\n4\n', out: '10\n' });
check('stdin each', ['sqrt'], { input: '4\n9\n', out: '2\n3\n' });
check('placeholder', ['convert', '-', 'F', 'C'], { input: '212\n', out: '100\n' });
check('script', [], { input: 'x = 4\nx^2\nans/2\n', out: '16\n8\n' });
check('raw lists when piped', ['primes', '10'], { out: '2\n3\n5\n7\n' });
check('json', ['-o', 'json', 'factorial', '25'], { out: '{"result":"15511210043330985984000000"}\n' });
check('check true', ['--check', '3 > 2'], { out: '' });
check('check false', ['--check', '3 < 2'], { code: 1, out: '' });
check('calculation error', ['1/0'], { code: 1, out: '', err: 'calc: Division by zero\n' });
check('usage error', ['nosuchop', '1'], { code: 2, out: '', err: /Unknown operation/ });
check('input error', ['sum', '-i', 'no-such-file.txt'], { code: 3, err: /File not found/ });
check('limit', ['factorial', '1000000'], { code: 4, err: /limited/ });
check('completion', ['completion', 'bash'], { out: /complete -o default -F _calc_complete calc/ });
check('help', ['help', 'convert'], { out: /Usage: calc convert <value> <from> <to>/ });

// A writer that is slow to start: stdin must be read as a stream, not with one synchronous read.
await new Promise((done) => {
  const child = spawn(cmd, [...prefix, 'mean'], { stdio: ['pipe', 'pipe', 'pipe'] });
  let out = '';
  child.stdout.on('data', (d) => (out += d));
  setTimeout(() => child.stdin.write('1 2 '), 300);
  setTimeout(() => child.stdin.end('3 4\n'), 600);
  child.on('close', (code) => {
    report('slow stdin writer', [...(code !== 0 ? [`exit ${code}`] : []), ...(out !== '2.5\n' ? [`stdout ${JSON.stringify(out)}`] : [])]);
    done();
  });
});

// A reader that closes early (calc primes … | head -1): no error, no stack trace.
await new Promise((done) => {
  const child = spawn(cmd, [...prefix, 'primes', '10000000'], { stdio: ['ignore', 'pipe', 'pipe'] });
  let err = '';
  child.stderr.on('data', (d) => (err += d));
  child.stdout.once('data', () => child.stdout.destroy());
  child.on('close', (code) => {
    report('closed pipe', [
      ...(code !== 0 && code !== null ? [`exit ${code}`] : []),
      ...(err ? [`stderr ${JSON.stringify(err.slice(0, 200))}`] : []),
    ]);
    done();
  });
});

if (failures) {
  console.log(`\n${failures} smoke test(s) failed`);
  process.exit(1);
}
console.log('\nAll smoke tests passed');

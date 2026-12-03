import { run } from '../src/cli/app.js';
import type { Io } from '../src/cli/io.js';
import { splitWords } from '../src/cli/words.js';

export interface Result {
  code: number;
  out: string;
  err: string;
}

export interface RunOptions {
  /** Text piped to stdin; when undefined, stdin is a terminal. */
  stdin?: string;
  env?: Record<string, string>;
  /** Whether stdout is a terminal (default false, like a pipe or a test runner). */
  tty?: boolean;
}

/** Runs calc in-process with fake stdin/stdout/stderr. */
export async function calc(args: string | string[], opts: RunOptions = {}): Promise<Result> {
  const argv = typeof args === 'string' ? splitWords(args) : args;
  let out = '';
  let err = '';
  const io: Io = {
    env: { ...opts.env },
    stdinIsTTY: opts.stdin === undefined,
    stdoutIsTTY: opts.tty ?? false,
    stderrIsTTY: false,
    platform: 'linux',
    readStdin: async () => opts.stdin ?? '',
    out: (s) => (out += s),
    err: (s) => (err += s),
  };
  const code = await run(argv, io);
  return { code, out, err };
}

/** Runs calc and returns trimmed stdout, failing the test with stderr if it exits non-zero. */
export async function value(args: string | string[], opts: RunOptions = {}): Promise<string> {
  const r = await calc(args, opts);
  if (r.code !== 0) throw new Error(`calc ${typeof args === 'string' ? args : args.join(' ')} exited ${r.code}: ${r.err}`);
  return r.out.trimEnd();
}

/**
 * Runs a documented example such as `seq 5 12 | calc count` or `calc mean 2 4 6`. Supports the
 * `seq a [b] | ` prefix used in examples.
 */
export async function example(command: string): Promise<Result> {
  let stdin: string | undefined;
  let rest = command;
  const seq = /^seq (\d+)(?: (\d+))? \| (.*)$/.exec(command);
  if (seq) {
    const [from, to] = seq[2] ? [Number(seq[1]), Number(seq[2])] : [1, Number(seq[1])];
    stdin = Array.from({ length: to - from + 1 }, (_, i) => from + i).join('\n') + '\n';
    rest = seq[3];
  }
  const words = splitWords(rest);
  if (words[0] !== 'calc') throw new Error(`Example doesn't start with calc: ${command}`);
  return calc(words.slice(1), { stdin, tty: true });
}

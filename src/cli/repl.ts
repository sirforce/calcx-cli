import { chmodSync, closeSync, constants, mkdirSync, openSync, readFileSync, writeSync } from 'node:fs';
import { homedir } from 'node:os';
import { dirname, join } from 'node:path';
import { createInterface, type Interface } from 'node:readline';
import { usageError } from '../core/errors.js';
import { assertFinite, formatText, toNumber } from '../core/value.js';
import { CONSTANTS, functionNames } from '../expr/functions.js';
import { operationNames } from '../ops/index.js';
import { OUTPUT_MODES, type OutputMode } from './args.js';
import type { Session } from './app.js';
import { helpFor } from './help.js';
import { VERSION } from './version.js';

const HISTORY_LIMIT = 1000;

/** History file location; undefined when history is turned off (CALC_HISTORY=0). */
export function historyPath(env: Readonly<Record<string, string | undefined>>, platform: NodeJS.Platform): string | undefined {
  if (env.CALC_HISTORY === '0' || env.CALC_HISTORY?.toLowerCase() === 'off') return undefined;
  if (env.CALC_HOME) return join(env.CALC_HOME, 'history');
  if (platform === 'win32') return join(env.LOCALAPPDATA ?? join(homedir(), 'AppData', 'Local'), 'calc', 'history');
  return join(env.XDG_STATE_HOME || join(homedir(), '.local', 'state'), 'calc', 'history');
}

function loadHistory(path: string | undefined): string[] {
  if (!path) return [];
  try {
    return readFileSync(path, 'utf8').split('\n').filter(Boolean).slice(-HISTORY_LIMIT).reverse();
  } catch {
    return [];
  }
}

/** Saves history readable only by the user (0600, folder 0700), without following a symlink at the file. */
function saveHistory(path: string | undefined, history: readonly string[]): void {
  if (!path) return;
  try {
    mkdirSync(dirname(path), { recursive: true, mode: 0o700 });
    const flags = constants.O_WRONLY | constants.O_CREAT | constants.O_TRUNC | (constants.O_NOFOLLOW ?? 0);
    const fd = openSync(path, flags, 0o600);
    try {
      writeSync(fd, `${[...history].reverse().slice(-HISTORY_LIMIT).join('\n')}\n`);
    } finally {
      closeSync(fd);
    }
    if (process.platform !== 'win32') chmodSync(path, 0o600);
  } catch {
    // History is a convenience: never fail a session because it couldn't be saved.
  }
}

const META_HELP = `Interactive mode

  Type an expression (2^10, r = 3, pi * r^2) or an operation (sqrt 2, convert 5 km mi, fib --sequence 10).
  'ans' is the previous result. Tab completes names; ↑/↓ recall history; Ctrl+C clears the line;
  Ctrl+D or :quit exits.

  :help [topic]          this help, or help for an operation or topic (expressions, scripting, units)
  :vars                  list variables
  :clear                 forget all variables
  :degrees, :radians     angle unit for trigonometry
  :precision <n|off>     round results to n decimal places
  :output <mode>         text, raw or json
  :quit                  exit (also :q, exit, quit)
`;

export function startRepl(session: Session): Promise<number> {
  const { io, ctx } = session;
  const path = historyPath(io.env, io.platform);
  const out = (s: string): void => io.out(s);

  const completer = (line: string): [string[], string] => {
    const word = /[A-Za-z_:][\w-]*$/.exec(line)?.[0] ?? '';
    const isFirst = line.trimStart() === word;
    const pool = word.startsWith(':')
      ? [':help', ':vars', ':clear', ':degrees', ':radians', ':precision', ':output', ':quit']
      : [...(isFirst ? operationNames() : []), ...functionNames(), ...Object.keys(CONSTANTS), ...ctx.vars.keys()];
    const hits = [...new Set(pool)].filter((c) => c.startsWith(word)).sort();
    return [hits, word];
  };

  const rl: Interface = createInterface({
    input: process.stdin,
    output: process.stdout,
    prompt: 'calc> ',
    completer,
    history: loadHistory(path),
    historySize: HISTORY_LIMIT,
    removeHistoryDuplicates: true,
    terminal: true,
  });

  out(`calc ${VERSION} — type :help for help, Tab to complete, ↑/↓ for history, :quit to exit\n`);

  const meta = (line: string): boolean => {
    const [cmd, ...args] = line.slice(1).trim().split(/\s+/);
    switch (cmd) {
      case 'help':
      case 'h':
      case '?':
        out(args[0] ? helpFor(args[0]) : META_HELP);
        return true;
      case 'vars':
        if (ctx.vars.size === 0) out('(no variables)\n');
        for (const [k, v] of ctx.vars) out(`${k} = ${formatText(v, session.format)}\n`);
        return true;
      case 'clear':
        ctx.vars.clear();
        return true;
      case 'degrees':
      case 'deg':
        ctx.angle = 'deg';
        return true;
      case 'radians':
      case 'rad':
        ctx.angle = 'rad';
        return true;
      case 'precision': {
        const v = args[0];
        if (v === undefined || v === 'off') session.format.precision = undefined;
        else if (/^\d+$/.test(v) && Number(v) <= 100) session.format.precision = Number(v);
        else throw usageError(':precision takes a number of decimal places (0–100) or off');
        return true;
      }
      case 'output': {
        const mode = args[0]?.toLowerCase() as OutputMode;
        if (!OUTPUT_MODES.includes(mode) || mode === 'auto') throw usageError(':output takes text, raw or json');
        session.mode = mode;
        return true;
      }
      case 'quit':
      case 'q':
      case 'exit':
        rl.close();
        return true;
    }
    throw usageError(`Unknown command :${cmd}`, 'Type :help for the list.');
  };

  let closed = false;
  return new Promise((resolve) => {
    rl.on('line', (input) => {
      const line = input.trim();
      try {
        if (line === 'exit' || line === 'quit') {
          rl.close();
          return;
        }
        if (line.startsWith(':')) {
          meta(line);
        } else if (line !== '') {
          const value = session.runLine(line, true);
          if (value !== undefined) {
            assertFinite(value);
            session.print(value);
            const n = typeof value === 'bigint' ? value : toNumber(value);
            if (n !== undefined) ctx.vars.set('ans', n);
          }
        }
      } catch (e) {
        session.fail(e);
      }
      session.firstError = 0; // errors in an interactive session don't decide its exit code
      if (!closed) rl.prompt();
    });
    rl.on('SIGINT', () => {
      if (rl.line === '') {
        rl.close();
        return;
      }
      rl.write(null, { ctrl: true, name: 'u' });
      out('\n');
      rl.prompt();
    });
    rl.on('close', () => {
      closed = true;
      saveHistory(path, (rl as unknown as { history: string[] }).history ?? []);
      out('\n');
      resolve(0);
    });
    rl.prompt();
  });
}

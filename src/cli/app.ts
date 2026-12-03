import { CalcError, ExitCode, inputError, usageError } from '../core/errors.js';
import { createContext, type Context } from '../core/context.js';
import { SeededRandom } from '../core/random.js';
import { assertFinite, formatRaw, formatText, isList, toJson, toNumber, type FormatOptions, type Value } from '../core/value.js';
import { runProgram } from '../expr/evaluate.js';
import { CONSTANTS, isFunctionName } from '../expr/functions.js';
import { parseProgram } from '../expr/parser.js';
import { detectFormat, parseNumbers, readInput } from '../input/numbers.js';
import { bindArgs } from '../ops/bind.js';
import { COMMANDS, findOperation, REMOVED, similarOperations } from '../ops/index.js';
import { normalizeConvertArgs } from '../ops/misc.js';
import { usageOf, type Operation } from '../ops/types.js';
import { applyEnvironment, defaultOptions, parseArgs, type GlobalOptions, type OutputMode } from './args.js';
import { completionScript, complete } from './completion.js';
import { helpFor, listOperations, listUnits, overview } from './help.js';
import { sanitize, useColor, type Io } from './io.js';
import { VERSION } from './version.js';
import { splitWords } from './words.js';

/** One calc run: options, evaluation state and output, shared by every mode. */
export class Session {
  readonly ctx: Context;
  readonly format: { -readonly [K in keyof FormatOptions]: FormatOptions[K] };
  mode: Exclude<OutputMode, 'auto'>;
  private readonly color: boolean;
  /** The first failure's exit code, for modes that keep going after an error (scripts, piped lists). */
  firstError: number = ExitCode.Success;
  /** For --check: whether every result so far was true. */
  allTrue = true;

  constructor(
    readonly io: Io,
    readonly options: GlobalOptions,
  ) {
    this.ctx = createContext({ angle: options.angle ?? 'rad' });
    if (options.seed !== undefined) this.ctx.random = new SeededRandom(options.seed);
    this.format = { precision: options.precision, fullPrecision: options.fullPrecision, group: options.group, base: options.base };
    this.mode = options.output === undefined || options.output === 'auto' ? (io.stdoutIsTTY ? 'text' : 'raw') : options.output;
    this.color = useColor(io, options.noColor);
  }

  /** Writes one result in the selected output mode. */
  print(value: Value): void {
    if (this.options.check) {
      this.allTrue &&= truthy(value);
      return;
    }
    if (this.mode === 'json') {
      this.io.out(`${JSON.stringify({ result: toJson(value, this.format) })}\n`);
    } else if (this.mode === 'raw') {
      if (isList(value) && value.length === 0) return; // nothing to print, not even a blank line
      this.io.out(`${formatRaw(value, this.format)}\n`);
    } else {
      this.io.out(`${formatText(value, this.format)}\n`);
    }
  }

  /** Reports an error on stderr (and as {"error": …} on stdout in JSON mode); returns its exit code. */
  fail(e: unknown, where?: string): number {
    const known = e instanceof CalcError;
    const code = known ? e.exitCode : ExitCode.CalculationError;
    let message = known ? e.message : `internal error: ${(e as Error)?.message ?? String(e)}`;
    if (where) message = `${where}: ${message}`;
    const red = (s: string): string => (this.color ? `\x1b[31m${s}\x1b[0m` : s);
    const dim = (s: string): string => (this.color ? `\x1b[2m${s}\x1b[0m` : s);
    this.io.err(`${red('calc:')} ${sanitize(message)}\n`);
    if (known && e.hint) this.io.err(`${dim(sanitize(e.hint))}\n`);
    if (!known) this.io.err(`${dim('This is a bug in calc. Please report it: https://github.com/sirforce/calc-cli/issues')}\n`);
    if (!known && this.io.env.CALC_DEBUG) this.io.err(`${(e as Error)?.stack ?? ''}\n`);
    if (this.mode === 'json' && !this.options.check) this.io.out(`${JSON.stringify({ error: message, exitCode: code })}\n`);
    if (this.firstError === ExitCode.Success) this.firstError = code;
    return code;
  }

  /** The exit code at the end of a run. */
  exitCode(): number {
    if (this.firstError !== ExitCode.Success) return this.firstError;
    if (this.options.check && !this.allTrue) return ExitCode.CalculationError;
    return ExitCode.Success;
  }

  // ------------------------------------------------------------ operations

  invoke(op: Operation, raw: readonly string[], flags: ReadonlySet<string>): Value {
    const args = bindArgs(op, op.name === 'convert' ? normalizeConvertArgs([...raw]) : raw, this.ctx);
    const value = op.run({ args, flags, ctx: this.ctx });
    assertFinite(value);
    return value;
  }

  /** Reads numbers for an operation from --input, or from piped stdin. */
  async readNumbers(path: string): Promise<number[]> {
    const format = this.options.inputFormat ?? (path === '-' ? 'text' : detectFormat(path));
    const name = path === '-' ? 'stdin' : path;
    const content = await readInput(path, () => this.io.readStdin());
    return parseNumbers(content, name, {
      format,
      column: this.options.column,
      field: this.options.field,
      delimiter: this.options.delimiter,
      skipInvalid: this.options.skipInvalid,
    });
  }

  /** True when every argument before the list was given and the list itself is missing: calc npv 0.1 < flows. */
  private awaitsList(op: Operation, raw: readonly string[]): boolean {
    const index = op.params.findIndex((p) => p.variadic && p.kind !== 'text');
    return index > 0 && raw.length === index;
  }

  /** Runs an operation from the command line or a script line, feeding it piped or file input as needed. */
  async runOperation(op: Operation, raw: string[], opFlags: readonly string[], allowStdin: boolean): Promise<void> {
    const flags = resolveFlags(op, opFlags);
    let input: number[] | undefined;
    const placeholder = raw.includes('-');
    if (this.options.input !== undefined) {
      input = await this.readNumbers(this.options.input);
    } else if (
      allowStdin &&
      !this.io.stdinIsTTY &&
      (placeholder || (raw.length === 0 && op.stdin !== 'none') || this.awaitsList(op, raw))
    ) {
      input = await this.readNumbers('-');
    } else if (placeholder && op.params.some((p) => p.kind !== 'text')) {
      throw usageError(
        `${op.name}: '-' stands for each number from piped input, but nothing is piped`,
        `Example: seq 5 | calc ${usageOf(op).replace(/<[^>]+>/, '-')}`,
      );
    }

    if (input === undefined) {
      this.print(this.invoke(op, raw, flags));
      return;
    }

    const variadic = op.params.find((p) => p.variadic && p.kind !== 'text');
    if (placeholder || (!variadic && (op.stdin === 'each' || raw.length > 0))) {
      // One result per input number.
      const template = placeholder ? raw : [...raw, '-'];
      if (!placeholder && op.params.filter((p) => !p.optional).length !== raw.length + 1) {
        throw usageError(
          `${op.name} can't take its numbers from input like that`,
          `Mark where each number goes with '-', e.g. calc ${usageOf(op)}`,
        );
      }
      for (const x of input) {
        try {
          this.print(
            this.invoke(
              op,
              template.map((a) => (a === '-' ? String(x) : a)),
              flags,
            ),
          );
        } catch (e) {
          this.fail(e, `${op.name} ${x}`);
        }
      }
      return;
    }
    if (!variadic) throw usageError(`${op.name} doesn't read numbers from input`, `Usage: calc ${usageOf(op)}`);
    if (input.length === 0) throw inputError('The input contains no numbers');
    this.print(this.invoke(op, [...raw, ...input.map(String)], flags));
  }

  // ------------------------------------------------------------ expressions and scripts

  /**
   * Runs one line of a script or the REPL: an operation ("sqrt 2", "fib --sequence 10") or expression
   * statements ("r = 3; pi * r^2"). Returns the value to print, or undefined for a line that only assigns.
   */
  runLine(line: string, printAssignments: boolean): Value | undefined {
    const words = splitWords(line);
    const op = words.length > 0 && !looksLikeExpression(words, this.ctx) ? findOperation(words[0]) : undefined;
    if (op) {
      const parsed = parseArgs(words.slice(1));
      if (Object.entries(parsed.options).some(([k, v]) => v !== defaultOptions()[k as keyof GlobalOptions])) {
        throw usageError('Global options such as -p or -o go on the calc command line, not inside a script');
      }
      const flags = resolveFlags(op, parsed.opFlags);
      return this.invoke(op, parsed.positionals, flags);
    }
    const statements = parseProgram(line);
    const value = runProgram(statements, this.ctx);
    const last = statements[statements.length - 1];
    return last.type === 'assign' && !printAssignments ? undefined : value;
  }

  /** Evaluates every line of a script (a file, or piped stdin), printing one result per line. */
  runScript(content: string, name: string): void {
    content.split(/\r?\n/).forEach((text, i) => {
      const line = text.trim();
      if (line === '' || line.startsWith('#')) return;
      try {
        const value = this.runLine(line, false);
        if (value !== undefined) {
          assertFinite(value);
          this.print(value);
          const n = typeof value === 'bigint' ? value : toNumber(value);
          if (n !== undefined) this.ctx.vars.set('ans', n);
        }
      } catch (e) {
        this.fail(e, `${name}, line ${i + 1}`);
      }
    });
  }
}

const truthy = (v: Value): boolean => {
  if (typeof v === 'boolean') return v;
  if (typeof v === 'number') return v !== 0;
  if (typeof v === 'bigint') return v !== 0n;
  throw usageError('--check needs a true/false or numeric result');
};

/** Maps --int to --integer and so on, rejecting options the operation doesn't have. */
export function resolveFlags(op: Operation, opFlags: readonly string[]): Set<string> {
  const flags = new Set<string>();
  for (const name of opFlags) {
    const flag = op.flags?.find((f) => f.name === name || f.aliases?.includes(name));
    if (!flag) {
      const own = op.flags?.length ? ` ${op.name} accepts: ${op.flags.map((f) => `--${f.name}`).join(', ')}.` : '';
      throw usageError(`Unknown option --${name}`, `Run 'calc --help' for global options.${own}`);
    }
    flags.add(flag.name);
  }
  return flags;
}

/** Whether words such as ["x", "=", "5"] or ["pi", "/", "2"] form an expression rather than an operation call. */
function looksLikeExpression(words: string[], ctx: Context): boolean {
  const first = words[0];
  if (!/^[A-Za-z_][\w-]*$/.test(first)) return true;
  if (words[1] === '-' && findOperation(first)) return false; // calc convert - F C: '-' is the stdin placeholder
  if (first in CONSTANTS || ctx.vars.has(first) || (isFunctionName(first) && !findOperation(first))) return true;
  // "x = 5", "pi / 2", "ans * 3": the second word is an operator. "-5" or "-pi" is a negative argument.
  return words.length > 1 && (/^(\*\*|==|!=|<=|>=|&&|\|\||<<|>>|[-+*/^%=<>&|!])$/.test(words[1]) || /^[*/^%=<>&|]/.test(words[1]));
}

function unknownOperation(name: string): CalcError {
  const similar = similarOperations(name);
  return usageError(
    `Unknown operation '${name}'`,
    similar.length
      ? `Did you mean: ${similar.join(', ')}? Run 'calc list' for all operations.`
      : "Run 'calc list' for all operations, or 'calc help expressions' for expression syntax.",
  );
}

/** Runs calc with the given arguments (without the program name). Returns the exit code. */
export async function run(argv: readonly string[], io: Io): Promise<number> {
  const options = defaultOptions();
  let session: Session | undefined;
  try {
    applyEnvironment(options, io.env);
    const { positionals, opFlags } = parseArgs(argv, options);
    session = new Session(io, options);
    const s = session;

    if (options.version) {
      io.out(`calc ${VERSION}\n`);
      return ExitCode.Success;
    }

    const [first, ...rest] = positionals;
    const command = first?.toLowerCase();

    if (options.help || command === 'help') {
      const topic = command === 'help' ? rest[0] : first;
      io.out(topic ? helpFor(topic) : overview());
      return ExitCode.Success;
    }

    if (command === '__complete') {
      io.out(
        complete(rest[0] ?? '')
          .map((c) => `${c}\n`)
          .join(''),
      );
      return ExitCode.Success;
    }

    if (first === undefined) {
      if (opFlags.length) throw usageError(`Unknown option --${opFlags[0]}`, "Run 'calc --help' for options.");
      if (options.file !== undefined) {
        s.runScript(await readInput(options.file, () => io.readStdin()), options.file === '-' ? 'stdin' : options.file);
        return s.exitCode();
      }
      if (!io.stdinIsTTY) {
        s.runScript(await io.readStdin(), 'stdin');
        return s.exitCode();
      }
      const { startRepl } = await import('./repl.js');
      return await startRepl(s);
    }

    if ((COMMANDS as readonly string[]).includes(command!)) {
      return await runCommand(command!, rest, opFlags, s);
    }

    if (options.file !== undefined) throw usageError('--file evaluates a whole file; it takes no other arguments');

    const op = findOperation(first);
    if (op && !looksLikeExpression(positionals, s.ctx)) {
      await s.runOperation(op, rest, opFlags, true);
      return s.exitCode();
    }
    if (REMOVED[command!]) throw usageError(REMOVED[command!]);
    if (opFlags.length) throw usageError(`Unknown option --${opFlags[0]}`, "Run 'calc --help' for options.");

    // An expression: calc "2 + 2", calc 2 + 2, calc "sqrt(2)".
    if (positionals.length > 1 && /^[A-Za-z_]\w*$/.test(first) && !looksLikeExpression(positionals, s.ctx)) throw unknownOperation(first);
    let value: Value;
    try {
      value = runProgram(parseProgram(positionals.join(' ')), s.ctx);
    } catch (e) {
      if (positionals.length === 1 && /^[A-Za-z_][\w-]*$/.test(first) && e instanceof CalcError && /Unknown name/.test(e.message)) {
        throw unknownOperation(first);
      }
      throw e;
    }
    assertFinite(value);
    s.print(value);
    return s.exitCode();
  } catch (e) {
    return (session ?? new Session(io, options)).fail(e);
  }
}

async function runCommand(command: string, args: string[], opFlags: string[], s: Session): Promise<number> {
  const { io } = s;
  if (opFlags.length) throw usageError(`Unknown option --${opFlags[0]}`);
  switch (command) {
    case 'version':
      io.out(`calc ${VERSION}\n`);
      return ExitCode.Success;
    case 'list':
      io.out(listOperations(args[0], s.mode === 'json'));
      return ExitCode.Success;
    case 'units':
      io.out(listUnits(args[0], s.mode === 'json'));
      return ExitCode.Success;
    case 'completion': {
      if (args.length !== 1) throw usageError('Usage: calc completion <bash|zsh|fish|pwsh>');
      io.out(completionScript(args[0]));
      return ExitCode.Success;
    }
    case 'batch': {
      // calc 1.x: calc batch <operation> <file> [--format f] [--column c] [--field f] [--delimiter d]
      if (args.length !== 2) throw usageError('Usage: calc batch <operation> <file>', 'Prefer: calc <operation> --input <file>');
      const op = findOperation(args[0]);
      if (!op) throw unknownOperation(args[0]);
      if (!op.params.some((p) => p.variadic && p.kind !== 'text')) throw usageError(`${op.name} doesn't take a list of numbers`);
      s.options.input = args[1];
      await s.runOperation(op, [], [], false);
      return s.exitCode();
    }
  }
  throw usageError(`Unknown command ${command}`);
}

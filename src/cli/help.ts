import { usageError } from '../core/errors.js';
import { CONSTANT_DOCS, FUNCTIONS } from '../expr/functions.js';
import { findOperation, OPERATIONS, operationsByCategory } from '../ops/index.js';
import { CATEGORIES, usageOf, type Operation } from '../ops/types.js';
import { UNITS, type UnitCategory } from '../units.js';
import { OPTIONS } from './args.js';
import { VERSION } from './version.js';

const REPO = 'https://github.com/sirforce/calc-cli';

/** Wraps words to a width, indenting continuation lines. */
function wrap(text: string, width: number, indent: number): string {
  const lines: string[] = [];
  let line = '';
  for (const word of text.split(/\s+/)) {
    if (line && line.length + 1 + word.length > width - indent) {
      lines.push(line);
      line = word;
    } else line = line ? `${line} ${word}` : word;
  }
  if (line) lines.push(line);
  return lines.join(`\n${' '.repeat(indent)}`);
}

function optionsTable(): string {
  const rows = OPTIONS.filter((o) => !o.hidden).map((o) => {
    const names = `${o.short ? `-${o.short}, ` : '    '}--${o.long}${o.value ? ` <${o.value}>` : ''}`;
    return [names, o.summary + (o.env ? ` [env: ${o.env}]` : '')] as const;
  });
  const width = Math.max(...rows.map(([n]) => n.length)) + 2;
  return rows.map(([n, s]) => `  ${n.padEnd(width)}${wrap(s, 100, width + 2)}`).join('\n');
}

export function overview(): string {
  const categories = operationsByCategory()
    .map(([c, ops]) => `  ${c.padEnd(20)}${wrap(ops.map((o) => o.name).join(' '), 100, 22)}`)
    .join('\n');
  return `calc ${VERSION} — a calculator for the command line, scripts and pipelines

Usage:
  calc <expression>               calc "2 * (3 + 4)"     calc "sqrt(2) / 2"     calc 2^64
  calc <operation> [args...]      calc mean 2 4 6        calc convert 5 km mi
  … | calc <operation>            seq 100 | calc sum     du -k * | cut -f1 | calc stats
  … | calc                        printf '1+1\\n2^10\\n' | calc    (one result per line)
  calc                            interactive mode (on a terminal)

Operations (calc list for summaries, calc help <operation> for details):
${categories}

Help topics:
  calc help expressions           operators, functions and constants
  calc help scripting             piping, output formats, exit codes, environment variables
  calc units                      every unit for convert

Options (anywhere on the line; -- ends options):
${optionsTable()}

Commands:
  list [category]                 operations with summaries (-o json for scripts)
  units [category]                units for convert
  completion <shell>              Tab-completion script for bash, zsh, fish or pwsh
  version                         same as --version

${REPO}
`;
}

function operationHelp(op: Operation): string {
  const parts: string[] = [`calc ${op.name} — ${op.summary}`, '', `Usage: calc ${usageOf(op)}`];
  if (op.details) parts.push('', wrap(op.details, 100, 0));
  if (op.flags?.length) {
    parts.push('', 'Options:');
    for (const f of op.flags) {
      const names = [f.name, ...(f.aliases ?? [])].map((n) => `--${n}`).join(', ');
      parts.push(`  ${names.padEnd(20)}${f.summary}`);
    }
  }
  const choices = op.params.filter((p) => p.choices);
  for (const p of choices) parts.push('', `<${p.name}> is one of: ${p.choices!.join(', ')}`);
  const variadic = op.params.find((p) => p.variadic && p.kind !== 'text');
  if (op.stdin === 'list' || variadic) {
    parts.push(
      '',
      `Numbers can also come from a file (--input <file>) or, with no <${variadic?.name ?? 'x'}> arguments, from piped stdin.`,
    );
  } else if (op.stdin === 'each') {
    parts.push('', `Piped numbers: with no arguments, calc ${op.name} runs once for each number on stdin.`);
  } else if (op.params.some((p) => p.kind !== 'text')) {
    parts.push('', "Piped numbers: put '-' where each number from stdin should go.");
  }
  if (op.predicate) parts.push('', 'Answers true or false. With --check, nothing is printed and the exit code is 0 for true, 1 for false.');
  parts.push('', 'Examples:');
  for (const [cmd, out] of op.examples) parts.push(`  $ ${cmd}`, ...out.split('\n').map((l) => `  ${l}`));
  if (op.aliases?.length) parts.push('', `Also: ${op.aliases.join(', ')}`);
  return `${parts.join('\n')}\n`;
}

function expressionsHelp(): string {
  const width = Math.max(...FUNCTIONS.map((f) => f.signature.length)) + 2;
  const functions = FUNCTIONS.map((f) => `  ${f.signature.padEnd(width)}${f.summary}`).join('\n');
  const constants = CONSTANT_DOCS.map(([n, d]) => `  ${n.padEnd(width)}${d}`).join('\n');
  return `Expressions

  calc "2 * (3 + 4)"              calc "2^0.5"            calc "hypot(3, 4)"
  calc "r = 3; pi * r^2"          calc "0xff & 0b1010"    calc "5! / 3!"
  calc --check "$LOAD > 2.5" && echo busy

Numbers: 42  3.14  .5  6.02e23  1_000_000  0xff  0b1010  0o17

Operators, from lowest to highest precedence:
  ||  &&                          logical or, and (short-circuit); true is 1, false is 0
  <  <=  >  >=  ==  !=            comparisons, giving true or false
  |   &                           bitwise or, and (integers; use xor(a, b) for exclusive or)
  <<  >>                          bit shifts
  +  -                            addition, subtraction
  *  /  %                         multiplication, division, remainder (sign of the dividend)
  2pi  3x  2(1 + 2)               implicit multiplication, at the same precedence as *
  -x  +x  ~x  !x                  negation, bitwise not, logical not
  ^  **                           power, right-associative: 2^3^2 = 2^9; -2^2 = -4
  n!                              factorial

Statements are separated by ';'. "name = expression" assigns a variable; in interactive mode and in
scripts, variables last for the whole session and 'ans' holds the previous result.

Functions (angles in radians unless --degrees):
${functions}

Constants:
${constants}

Results print with 15 significant digits, which hides binary floating-point noise (0.1 + 0.2 prints 0.3).
Comparisons use the exact values, so 0.1 + 0.2 == 0.3 is false. Use --full-precision to see every digit,
or round(x, digits) before comparing.
`;
}

function scriptingHelp(): string {
  return `Scripting with calc

Input
  calc <op> 1 2 3                 numbers as arguments; each argument may be an expression (0.065/12)
  seq 100 | calc sum              an operation taking a list reads every number from stdin
  seq 5 | calc sqrt               a single-number operation runs once per number from stdin
  cat temps | calc convert - F C  '-' marks where each piped number goes
  calc mean -i data.csv --column price      numbers from a file: text, CSV/TSV, JSON or JSON Lines
  printf 'x = 2\\nx^10\\n' | calc   with no operation, each line of stdin is evaluated (# comments)
  calc -f script.calc             the same, from a file

Output (-o / --output)
  auto    text on a terminal, raw when piped (the default)
  text    for people: lists on one line ("2, 3, 5"), points as (x, y)
  raw     for pipes: one list item per line, point coordinates separated by spaces, records as key<TAB>value
  json    one JSON document per result: {"result": …}; errors are {"error": "…", "exitCode": n} on stdout
          too, so output stays aligned with input. Integers beyond 2^53 are JSON strings, so no digits
          are lost.

  stdout carries only results; errors and hints go to stderr.

Exit codes
  0    success (with --check: true)
  1    the calculation failed, e.g. division by zero (with --check: false)
  2    invalid usage: unknown operation or option, wrong arguments
  3    input could not be read or parsed (missing file, bad CSV/JSON, non-numeric data)
  4    a safety limit was reached (a result or input too large to handle quickly)
  130  interrupted (Ctrl+C)

  When several lines or numbers are processed, calc keeps going after an error and exits with the
  first error's code.

Environment
  CALC_OUTPUT      default for --output
  CALC_PRECISION   default for --precision
  CALC_ANGLE       rad or deg
  CALC_HOME        folder for interactive history (default: ~/.local/state/calc, %LOCALAPPDATA%\\calc)
  CALC_HISTORY     0 to turn off interactive history
  NO_COLOR         turn off color

Examples
  total=$(calc sum -i invoice.csv --column amount -p 2)
  calc --check "$(df --output=pcent / | tail -1 | tr -d ' %') > 90" && echo "disk almost full"
  for f in *.log; do wc -l < "$f"; done | calc stats
  calc fib --sequence 20 | paste -sd+ | calc
`;
}

export function helpFor(topic: string): string {
  const t = topic.toLowerCase();
  if (t === 'expressions' || t === 'expression' || t === 'functions' || t === 'syntax') return expressionsHelp();
  if (t === 'scripting' || t === 'script' || t === 'pipes' || t === 'exit-codes' || t === 'output') return scriptingHelp();
  if (t === 'units') return listUnits(undefined, false);
  if (t === 'options') return `Options:\n${optionsTable()}\n`;
  const op = findOperation(t);
  if (op) return operationHelp(op);
  throw usageError(`No help for '${topic}'`, "Run 'calc list' for operations; topics are expressions, scripting, units and options.");
}

export function listOperations(category: string | undefined, json: boolean): string {
  let ops = OPERATIONS;
  if (category) {
    const match = CATEGORIES.find((c) => c.toLowerCase().startsWith(category.toLowerCase()));
    if (!match) throw usageError(`Unknown category '${category}'`, `Categories: ${CATEGORIES.join(', ')}`);
    ops = OPERATIONS.filter((op) => op.category === match);
  }
  if (json) {
    return `${JSON.stringify(ops.map((op) => ({ name: op.name, aliases: op.aliases ?? [], category: op.category, summary: op.summary, usage: `calc ${usageOf(op)}` })))}\n`;
  }
  const width = Math.max(...ops.map((op) => op.name.length)) + 2;
  return operationsByCategory()
    .map(([c, list]) => [c, list.filter((op) => ops.includes(op))] as const)
    .filter(([, list]) => list.length > 0)
    .map(([c, list]) => `${c}\n${list.map((op) => `  ${op.name.padEnd(width)}${wrap(op.summary, 100, width + 2)}`).join('\n')}`)
    .join('\n\n')
    .concat('\n');
}

export function listUnits(category: string | undefined, json: boolean): string {
  const categories = [...new Set(UNITS.map((u) => u.category))];
  let selected: UnitCategory[] = categories;
  if (category) {
    const match = categories.find((c) => c.startsWith(category.toLowerCase()));
    if (!match) throw usageError(`Unknown unit category '${category}'`, `Categories: ${categories.join(', ')}`);
    selected = [match];
  }
  if (json) {
    return `${JSON.stringify(UNITS.filter((u) => selected.includes(u.category)).map((u) => ({ name: u.name, category: u.category, aliases: u.aliases })))}\n`;
  }
  return `${selected
    .map((c) => {
      const units = UNITS.filter((u) => u.category === c);
      const width = Math.max(...units.map((u) => u.name.length)) + 2;
      return `${c[0].toUpperCase()}${c.slice(1)}\n${units.map((u) => `  ${u.name.padEnd(width)}${u.aliases.join(', ')}`).join('\n')}`;
    })
    .join('\n\n')}\n`;
}

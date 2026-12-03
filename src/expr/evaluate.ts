import { calcError, usageError } from '../core/errors.js';
import type { Context } from '../core/context.js';
import { exact } from './exact.js';
import { parseExpression, parseProgram, type Node, type Statement } from './parser.js';
import { bitwise, CONSTANTS, factorialNumber, getFunction, isFunctionName, requireInteger, type Scalar } from './functions.js';

const num = (v: Scalar): number => (typeof v === 'boolean' ? (v ? 1 : 0) : v);
const truthy = (v: Scalar): boolean => (typeof v === 'boolean' ? v : v !== 0);

/** Names that can't be assigned, so `pi = 3` or `sin = 1` can't silently change later results. */
export function checkAssignable(name: string): void {
  if (name in CONSTANTS) throw usageError(`'${name}' is a constant and can't be assigned`);
  if (isFunctionName(name)) throw usageError(`'${name}' is a function name and can't be assigned`);
  if (name === 'true' || name === 'false') throw usageError(`'${name}' is reserved`);
}

function evalNode(node: Node, ctx: Context, locals?: ReadonlyMap<string, number>): Scalar {
  switch (node.type) {
    case 'number':
      return node.value;

    case 'name': {
      const local = locals?.get(node.name);
      if (local !== undefined) return local;
      if (node.name in CONSTANTS) return CONSTANTS[node.name];
      if (node.name === 'true') return true;
      if (node.name === 'false') return false;
      const v = ctx.vars.get(node.name);
      if (v !== undefined) return Number(v);
      if (isFunctionName(node.name)) {
        throw usageError(`'${node.name}' is a function: call it with parentheses, e.g. ${node.name}(2)`);
      }
      throw usageError(`Unknown name '${node.name}' at position ${node.pos}`, "Run 'calc help expressions' for functions and constants.");
    }

    case 'unary': {
      const v = evalNode(node.arg, ctx, locals);
      switch (node.op) {
        case '-':
          return -num(v);
        case '+':
          return num(v);
        case '!':
          return !truthy(v);
        case '~':
          return Number(~BigInt(requireInteger(num(v), '~')));
      }
      throw usageError(`Unknown operator ${node.op}`);
    }

    case 'postfix':
      return factorialNumber(num(evalNode(node.arg, ctx, locals)));

    case 'binary': {
      // && and || short-circuit, so "x != 0 && 1/x > 2" is safe.
      if (node.op === '&&') return truthy(evalNode(node.left, ctx, locals)) && truthy(evalNode(node.right, ctx, locals));
      if (node.op === '||') return truthy(evalNode(node.left, ctx, locals)) || truthy(evalNode(node.right, ctx, locals));
      const a = num(evalNode(node.left, ctx, locals));
      const b = num(evalNode(node.right, ctx, locals));
      switch (node.op) {
        case '+':
          return a + b;
        case '-':
          return a - b;
        case '*':
          return a * b;
        case '/':
          if (b === 0) throw calcError('Division by zero');
          return a / b;
        case '%':
          if (b === 0) throw calcError('Modulo by zero');
          return a % b;
        case '^': {
          if (a === 0 && b < 0) throw calcError('Zero raised to a negative power (division by zero)');
          const r = Math.pow(a, b);
          if (Number.isNaN(r)) throw calcError(`${a}^${b} is not a real number`);
          return r;
        }
        case '<':
          return a < b;
        case '<=':
          return a <= b;
        case '>':
          return a > b;
        case '>=':
          return a >= b;
        case '==':
          return a === b;
        case '!=':
          return a !== b;
        case '&':
          return bitwise(a, b, '&', (x, y) => x & y);
        case '|':
          return bitwise(a, b, '|', (x, y) => x | y);
        case '<<':
        case '>>': {
          requireInteger(b, node.op, 'shift amount');
          if (b < 0 || b > 1023) throw usageError(`${node.op}: the shift amount must be between 0 and 1023`);
          return bitwise(a, b, node.op, (x, y) => (node.op === '<<' ? x << y : x >> y));
        }
      }
      throw usageError(`Unknown operator ${node.op}`);
    }

    case 'call': {
      const def = getFunction(node.name)!;
      const n = node.args.length;
      if (n < def.min || n > def.max) {
        const expected = def.min === def.max ? `${def.min}` : def.max === Infinity ? `at least ${def.min}` : `${def.min} to ${def.max}`;
        throw usageError(
          `${node.name}() takes ${expected} argument${def.min === 1 && def.max === 1 ? '' : 's'}, got ${n}`,
          `Usage: ${def.signature}`,
        );
      }
      const r = def.fn(
        node.args.map((arg) => num(evalNode(arg, ctx, locals))),
        ctx,
      );
      if (typeof r === 'number' && Number.isNaN(r)) throw calcError(`${node.name}() is undefined for these arguments`);
      return r;
    }
  }
}

/**
 * Runs statements in order and returns the last value. Assignments store into ctx.vars; the value of an
 * assignment is the assigned value, so "x = 2" prints 2.
 */
export function runStatements(statements: readonly Statement[], ctx: Context): Scalar | bigint {
  let last: Scalar | bigint = 0;
  for (const s of statements) {
    if (s.type === 'assign') {
      checkAssignable(s.name);
      const v = exact(s.expr, ctx) ?? num(evalNode(s.expr, ctx));
      if (typeof v === 'number' && !Number.isFinite(v)) throw calcError(`The value assigned to ${s.name} is not a finite number`);
      ctx.vars.set(s.name, v);
      last = v;
    } else {
      last = evalNode(s.expr, ctx);
    }
  }
  return last;
}

/**
 * Runs a program. A program that is a single integer-only expression ("2^64", "30!", "0xff << 70") is
 * computed exactly and returned as a bigint; everything else is evaluated in double precision.
 */
export function runProgram(statements: readonly Statement[], ctx: Context): Scalar | bigint {
  if (statements.length === 1 && statements[0].type === 'expression') {
    const n = exact(statements[0].expr, ctx);
    if (n !== undefined) return n;
  }
  return runStatements(statements, ctx);
}

/** Evaluates expression text such as "r = 3; pi * r^2". */
export function evaluate(source: string, ctx: Context): Scalar | bigint {
  return runProgram(parseProgram(source), ctx);
}

/** Evaluates text that must produce a number (an operation's numeric argument, for example). */
export function evaluateNumber(source: string, ctx: Context): number {
  const v = num(evalNode(parseExpression(source), ctx));
  return v;
}

/**
 * Compiles f(x) for the calculus operations. Accepts "x^2 - 4", "f(x) = x^2", or a bare function name such
 * as "sin" (meaning sin(x)). The expression is parsed once; evaluation never re-parses or substitutes text.
 */
export function compileFunction(source: string, ctx: Context, variable = 'x'): (x: number) => number {
  let text = source.trim();
  const definition = /^[A-Za-z_]\w*\s*\(\s*([A-Za-z_]\w*)\s*\)\s*=(?!=)/.exec(text);
  if (definition) {
    variable = definition[1];
    text = text.slice(definition[0].length);
  } else if (/^[A-Za-z_]\w*$/.test(text) && isFunctionName(text)) {
    text = `${text}(${variable})`;
  }
  const node = parseExpression(text);
  const locals = new Map<string, number>();
  const f = (x: number): number => {
    locals.set(variable, x);
    return num(evalNode(node, ctx, locals));
  };
  // Evaluate once at 1 so unknown names are reported as usage errors, not as calculation failures.
  try {
    f(1);
  } catch (e) {
    if (e instanceof Error && /Unknown name|is a function/.test(e.message)) {
      throw usageError(
        `${e.message.replace(/ at position \d+/, '')} in f(${variable}) = ${source}`,
        `Write the function in terms of ${variable}, e.g. "${variable}^2 - 4".`,
      );
    }
  }
  return f;
}

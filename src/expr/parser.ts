import { Limits, usageError } from '../core/errors.js';
import { tokenize, type Token } from './lexer.js';
import { isFunctionName } from './functions.js';

export type Node =
  | { readonly type: 'number'; readonly value: number; readonly text: string }
  | { readonly type: 'name'; readonly name: string; readonly pos: number }
  | { readonly type: 'unary'; readonly op: string; readonly arg: Node }
  | { readonly type: 'postfix'; readonly op: '!'; readonly arg: Node }
  | { readonly type: 'binary'; readonly op: string; readonly left: Node; readonly right: Node }
  | { readonly type: 'call'; readonly name: string; readonly args: readonly Node[]; readonly pos: number };

export type Statement =
  | { readonly type: 'expression'; readonly expr: Node }
  | { readonly type: 'assign'; readonly name: string; readonly expr: Node; readonly pos: number };

/**
 * Operator precedence, lowest first (as in Python, comparisons bind looser than bitwise operators):
 *
 *   ||   &&   < <= > >= == !=   |   &   << >>   + -   * / % (and implicit ×)   unary - + ~ !   ^ **   postfix !
 *
 * `^` and `**` are right-associative and bind tighter than a leading minus: -2^2 = -4, 2^-1 = 0.5.
 */
const BINARY_LEVELS: ReadonlyArray<ReadonlySet<string>> = [
  new Set(['||']),
  new Set(['&&']),
  new Set(['<', '<=', '>', '>=', '==', '!=']),
  new Set(['|']),
  new Set(['&']),
  new Set(['<<', '>>']),
  new Set(['+', '-']),
  new Set(['*', '/', '%']),
];
const MULTIPLICATIVE = BINARY_LEVELS.length - 1;

class Parser {
  private index = 0;
  private depth = 0;

  constructor(private readonly tokens: Token[]) {}

  private peek(offset = 0): Token | undefined {
    return this.tokens[this.index + offset];
  }

  private next(): Token {
    return this.tokens[this.index++];
  }

  private describe(t: Token | undefined): string {
    return t ? `'${t.text}' at position ${t.pos}` : 'the end of the expression';
  }

  private expect(kind: Token['kind'], what: string): Token {
    const t = this.peek();
    if (!t || t.kind !== kind) throw usageError(`Expected ${what} but found ${this.describe(t)}`);
    return this.next();
  }

  private enter(): void {
    if (++this.depth > Limits.expressionDepth) {
      throw usageError(`The expression is nested more than ${Limits.expressionDepth} levels deep`);
    }
  }

  parseProgram(): Statement[] {
    const statements: Statement[] = [];
    while (this.index < this.tokens.length) {
      if (this.peek()?.kind === ';') {
        this.next();
        continue;
      }
      statements.push(this.parseStatement());
      const t = this.peek();
      if (t && t.kind !== ';') {
        throw usageError(`Unexpected ${this.describe(t)}`, this.hintFor(t));
      }
    }
    if (statements.length === 0) throw usageError('The expression is empty');
    return statements;
  }

  private hintFor(t: Token): string | undefined {
    if (t.kind === 'number' && this.peek(-1)?.kind === 'number') {
      return 'Put an operator between the numbers, e.g. "2 * 3". To apply an operation, name it first: calc add 2 3';
    }
    if (t.kind === ')') return 'Check that the parentheses are balanced.';
    return undefined;
  }

  private parseStatement(): Statement {
    const t = this.peek();
    if (t?.kind === 'ident' && this.peek(1)?.kind === '=') {
      this.index += 2;
      return { type: 'assign', name: t.text, expr: this.parseExpression(), pos: t.pos };
    }
    return { type: 'expression', expr: this.parseExpression() };
  }

  parseExpression(): Node {
    return this.parseBinary(0);
  }

  private parseBinary(level: number): Node {
    if (level === BINARY_LEVELS.length) return this.parseUnary();
    let left = this.parseBinary(level + 1);
    for (;;) {
      const t = this.peek();
      if (t?.kind === 'op' && BINARY_LEVELS[level].has(t.text)) {
        this.next();
        left = { type: 'binary', op: t.text, left, right: this.parseBinary(level + 1) };
      } else if (level === MULTIPLICATIVE && (t?.kind === 'ident' || t?.kind === '(')) {
        // Implicit multiplication: 2pi, 3x^2, 2(1 + 3), (a + b)(a - b). Same precedence as '*'.
        left = { type: 'binary', op: '*', left, right: this.parseBinary(level + 1) };
      } else {
        return left;
      }
    }
  }

  private parseUnary(): Node {
    const t = this.peek();
    if (t?.kind === 'op' && (t.text === '-' || t.text === '+' || t.text === '~' || t.text === '!')) {
      this.next();
      this.enter();
      const arg = this.parseUnary();
      this.depth--;
      return { type: 'unary', op: t.text, arg };
    }
    return this.parsePower();
  }

  private parsePower(): Node {
    const base = this.parsePostfix();
    const t = this.peek();
    if (t?.kind === 'op' && (t.text === '^' || t.text === '**')) {
      this.next();
      this.enter();
      const exponent = this.parseUnary(); // right-associative, and allows 2^-1
      this.depth--;
      return { type: 'binary', op: '^', left: base, right: exponent };
    }
    return base;
  }

  private parsePostfix(): Node {
    let node = this.parsePrimary();
    while (this.peek()?.kind === 'op' && this.peek()!.text === '!' && !this.startsOperand(1)) {
      this.next();
      node = { type: 'postfix', op: '!', arg: node };
    }
    return node;
  }

  /** Whether the token at offset starts an operand (so a preceding '!' is a prefix "not", not a factorial). */
  private startsOperand(offset: number): boolean {
    const t = this.peek(offset);
    return t?.kind === 'number' || t?.kind === 'ident' || t?.kind === '(';
  }

  private parsePrimary(): Node {
    const t = this.peek();
    if (!t) throw usageError('The expression ends too early: a number or name is missing at the end');
    if (t.kind === 'number') {
      this.next();
      return { type: 'number', value: t.value!, text: t.text };
    }
    if (t.kind === 'ident') {
      this.next();
      if (this.peek()?.kind === '(' && isFunctionName(t.text)) return this.parseCall(t);
      return { type: 'name', name: t.text, pos: t.pos };
    }
    if (t.kind === '(') {
      this.next();
      this.enter();
      const inner = this.parseExpression();
      this.depth--;
      this.expect(')', "')'");
      return inner;
    }
    throw usageError(`Unexpected ${this.describe(t)}`, t.kind === 'op' ? `A number or name is missing before '${t.text}'.` : undefined);
  }

  private parseCall(name: Token): Node {
    this.expect('(', "'('");
    this.enter();
    const args: Node[] = [];
    if (this.peek()?.kind !== ')') {
      for (;;) {
        args.push(this.parseExpression());
        if (this.peek()?.kind !== ',') break;
        this.next();
      }
    }
    this.depth--;
    this.expect(')', `')' to close ${name.text}(`);
    return { type: 'call', name: name.text, args, pos: name.pos };
  }
}

/** Parses one or more statements separated by ';', e.g. "r = 3; pi * r^2". */
export function parseProgram(source: string): Statement[] {
  const tokens = tokenize(source);
  return new Parser(tokens).parseProgram();
}

/** Parses a single expression (no assignments). */
export function parseExpression(source: string): Node {
  const statements = parseProgram(source);
  if (statements.length !== 1 || statements[0].type !== 'expression') {
    throw usageError('Expected a single expression');
  }
  return statements[0].expr;
}

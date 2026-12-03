/**
 * Exit codes. These are part of calc's public interface: scripts rely on them, so a code's meaning never
 * changes once released. Documented in the README under "Exit codes".
 */
export const ExitCode = {
  /** Success. With --check, the predicate was true. */
  Success: 0,
  /** The calculation failed (division by zero, a value outside a function's domain, no convergence…).
   *  With --check, the predicate was false. */
  CalculationError: 1,
  /** Invalid usage: unknown operation or option, wrong number or kind of arguments. */
  Usage: 2,
  /** Input could not be read or parsed: missing file, malformed CSV or JSON, non-numeric data. */
  Input: 3,
  /** A safety limit was reached (a result or input too large, or too much work). */
  Limit: 4,
  /** Interrupted with Ctrl+C. */
  Interrupted: 130,
} as const;

export type ExitCode = (typeof ExitCode)[keyof typeof ExitCode];

/** An expected failure, reported to the user as a message plus an exit code (never a stack trace). */
export class CalcError extends Error {
  readonly exitCode: ExitCode;
  /** An optional second line pointing the user at the fix, e.g. "Try 'calc help convert'." */
  readonly hint?: string;

  constructor(message: string, exitCode: ExitCode = ExitCode.CalculationError, hint?: string) {
    super(message);
    this.name = 'CalcError';
    this.exitCode = exitCode;
    this.hint = hint;
  }
}

/** The math is undefined for these values: division by zero, sqrt of a negative, no inverse… */
export const calcError = (message: string, hint?: string): CalcError => new CalcError(message, ExitCode.CalculationError, hint);

/** The arguments are not the right kind or number of things. */
export const usageError = (message: string, hint?: string): CalcError => new CalcError(message, ExitCode.Usage, hint);

/** Input data (a file or stdin) could not be read or understood. */
export const inputError = (message: string, hint?: string): CalcError => new CalcError(message, ExitCode.Input, hint);

/** A safety limit was reached. */
export const limitError = (message: string, hint?: string): CalcError => new CalcError(message, ExitCode.Limit, hint);

/**
 * Upper bounds that keep every operation fast and memory-safe, whatever the input. calc runs untrusted
 * arguments in scripts and pipelines, so no input may hang the process or exhaust memory.
 */
export const Limits = {
  /** Longest expression accepted, in characters. */
  expressionLength: 10_000,
  /** Deepest nesting of parentheses / function calls / unary operators in an expression. */
  expressionDepth: 200,
  /** Largest n for exact factorial (n! has ~35,660 digits). */
  factorial: 10_000,
  /** Largest n for exact Fibonacci numbers (F(n) has ~20,899 digits). */
  fibonacci: 100_000,
  /** Largest number of digits in an exact integer result (combinations, permutations, powers…). */
  integerDigits: 100_000,
  /** Largest number of terms in a generated list (sequences, random lists, primes). */
  listLength: 1_000_000,
  /** Largest upper bound for the prime sieve. */
  sieve: 100_000_000,
  /** Largest number of iterations for summations (harmonic, series, riemann, integrate). */
  iterations: 10_000_000,
  /** Largest input file or stdin, in bytes. */
  inputBytes: 256 * 1024 * 1024,
  /** Most numbers read from a file or stdin. */
  inputValues: 10_000_000,
} as const;

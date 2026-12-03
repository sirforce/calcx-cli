import { decode } from '../input/numbers.js';
import { limitError, Limits } from '../core/errors.js';

/** Everything calc touches in the outside world, injectable so the whole CLI can be tested in-process. */
export interface Io {
  readonly env: Readonly<Record<string, string | undefined>>;
  readonly stdinIsTTY: boolean;
  readonly stdoutIsTTY: boolean;
  readonly stderrIsTTY: boolean;
  /** Reads all of stdin (only called when stdin is not a terminal, or for "-"). */
  readStdin(): Promise<string>;
  out(text: string): void;
  err(text: string): void;
  readonly platform: NodeJS.Platform;
}

export function processIo(): Io {
  let stdin: Promise<string> | undefined;
  return {
    env: process.env,
    stdinIsTTY: !!process.stdin.isTTY,
    stdoutIsTTY: !!process.stdout.isTTY,
    stderrIsTTY: !!process.stderr.isTTY,
    platform: process.platform,
    readStdin() {
      // Read as a stream: a synchronous read of a pipe whose writer hasn't written yet fails with EAGAIN.
      stdin ??= new Promise<string>((resolve, reject) => {
        const chunks: Buffer[] = [];
        let total = 0;
        process.stdin.on('data', (chunk: Buffer) => {
          total += chunk.length;
          if (total > Limits.inputBytes) {
            process.stdin.destroy();
            reject(limitError(`stdin is larger than ${Limits.inputBytes / 1024 / 1024} MiB`));
            return;
          }
          chunks.push(chunk);
        });
        process.stdin.on('end', () => {
          try {
            resolve(decode(Buffer.concat(chunks), 'stdin'));
          } catch (e) {
            reject(e);
          }
        });
        process.stdin.on('error', reject);
      });
      return stdin;
    },
    out: (text) => void process.stdout.write(text),
    err: (text) => void process.stderr.write(text),
  };
}

/**
 * Escapes control characters (C0, DEL, C1) and bidirectional overrides in text calc echoes back, such as an
 * unknown unit name in an error message, so input can't inject terminal escape sequences.
 */
export function sanitize(text: string): string {
  // eslint-disable-next-line no-control-regex -- matching control characters is the point
  return text.replace(/[\x00-\x09\x0b-\x1f\x7f-\x9f\u202a-\u202e\u2066-\u2069]/g, (c) => {
    const code = c.charCodeAt(0);
    return code <= 0xff ? `\\x${code.toString(16).padStart(2, '0')}` : `\\u${code.toString(16).padStart(4, '0')}`;
  });
}

/** Whether to color stderr: a terminal, and neither NO_COLOR, --no-color nor TERM=dumb. */
export function useColor(io: Io, noColorFlag: boolean): boolean {
  if (noColorFlag || (io.env.NO_COLOR !== undefined && io.env.NO_COLOR !== '')) return false;
  if (io.env.TERM === 'dumb') return false;
  return io.stderrIsTTY;
}

#!/usr/bin/env node
import { run } from './cli/app.js';
import { processIo } from './cli/io.js';

// A closed pipe (calc primes 1000000 | head) is a normal way for a pipeline to end: stop quietly.
process.stdout.on('error', (e: NodeJS.ErrnoException) => {
  if (e.code === 'EPIPE') process.exit(0);
  throw e;
});

run(process.argv.slice(2), processIo()).then(
  (code) => {
    // Set the code rather than calling process.exit(), so buffered output to pipes is flushed first.
    process.exitCode = code;
  },
  (e: unknown) => {
    process.stderr.write(`calc: internal error: ${(e as Error)?.stack ?? String(e)}\n`);
    process.exitCode = 1;
  },
);

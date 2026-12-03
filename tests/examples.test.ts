import { describe, expect, it } from 'vitest';
import { OPERATIONS } from '../src/ops/index.js';
import { example } from './helpers.js';

// Every example shown by `calc help <operation>` is executed here, so the documentation can't drift.
describe('documented examples', () => {
  for (const op of OPERATIONS) {
    describe(op.name, () => {
      for (const [command, expected] of op.examples) {
        it(command, async () => {
          const r = await example(command);
          expect(r.err).toBe('');
          expect(r.out.trimEnd()).toBe(expected);
          expect(r.code).toBe(0);
        });
      }
    });
  }
});

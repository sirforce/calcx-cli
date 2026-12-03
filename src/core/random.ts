import { randomFillSync } from 'node:crypto';
import { usageError } from './errors.js';

/** A source of uniformly distributed doubles in [0, 1). */
export interface Random {
  /** A double in [0, 1) with 53 bits of randomness. */
  float(): number;
  /** An integer in [min, max], both inclusive, without modulo bias. */
  int(min: number, max: number): number;
}

abstract class RandomBase implements Random {
  protected abstract next32(): number;

  float(): number {
    // 27 + 26 bits → a uniformly distributed 53-bit fraction.
    const hi = this.next32() >>> 5;
    const lo = this.next32() >>> 6;
    return (hi * 67108864 + lo) / 9007199254740992;
  }

  int(min: number, max: number): number {
    const span = max - min + 1;
    if (!Number.isSafeInteger(span) || span <= 0) {
      throw usageError('The range is too large: max − min must be below 2^53');
    }
    // Rejection sampling over the largest multiple of span below 2^53 removes bias.
    const limit = Math.floor(9007199254740992 / span) * span;
    for (;;) {
      const r = Math.floor(this.float() * 9007199254740992);
      if (r < limit) return min + (r % span);
    }
  }
}

/** Operating-system randomness (crypto.randomFillSync). The default when no --seed is given. */
export class SystemRandom extends RandomBase {
  private readonly buffer = new Uint32Array(256);
  private index = 256;

  protected next32(): number {
    if (this.index >= this.buffer.length) {
      randomFillSync(this.buffer);
      this.index = 0;
    }
    return this.buffer[this.index++];
  }
}

/**
 * Reproducible randomness for --seed: sfc32 seeded through splitmix32. Deterministic across platforms and
 * calc versions (changing it is a breaking change). Not suitable for secrets — neither is the default
 * source's use here: calc's random numbers are for simulations, sampling and tests.
 */
export class SeededRandom extends RandomBase {
  private a: number;
  private b: number;
  private c: number;
  private d: number;

  constructor(seed: string) {
    super();
    // Hash the seed text (FNV-1a) so "42", "042" and "hello" are all valid, distinct seeds.
    let h = 0x811c9dc5;
    for (let i = 0; i < seed.length; i++) {
      h ^= seed.charCodeAt(i);
      h = Math.imul(h, 0x01000193);
    }
    const splitmix = (): number => {
      h = (h + 0x9e3779b9) | 0;
      let z = h;
      z = Math.imul(z ^ (z >>> 16), 0x85ebca6b);
      z = Math.imul(z ^ (z >>> 13), 0xc2b2ae35);
      return (z ^ (z >>> 16)) >>> 0;
    };
    this.a = splitmix();
    this.b = splitmix();
    this.c = splitmix();
    this.d = splitmix();
    for (let i = 0; i < 12; i++) this.next32();
  }

  protected next32(): number {
    const t = (((this.a + this.b) | 0) + this.d) | 0;
    this.d = (this.d + 1) | 0;
    this.a = this.b ^ (this.b >>> 9);
    this.b = (this.c + (this.c << 3)) | 0;
    this.c = (this.c << 21) | (this.c >>> 11);
    this.c = (this.c + t) | 0;
    return t >>> 0;
  }
}

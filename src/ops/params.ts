import type { Param } from './types.js';

/** Small constructors that keep operation tables readable. */
export const num = (name: string, extra: Partial<Param> = {}): Param => ({ name, kind: 'number', ...extra });
export const nums = (name: string, min = 1): Param => ({ name, kind: 'number', variadic: true, min });
export const int = (name: string, extra: Partial<Param> = {}): Param => ({ name, kind: 'integer', ...extra });
export const ints = (name: string, min = 1): Param => ({ name, kind: 'integer', variadic: true, min });
export const count = (name: string, extra: Partial<Param> = {}): Param => ({ name, kind: 'count', ...extra });
export const text = (name: string, extra: Partial<Param> = {}): Param => ({ name, kind: 'text', ...extra });
export const optional = (p: Param): Param => ({ ...p, optional: true });

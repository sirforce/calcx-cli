declare const __CALC_VERSION__: string;

/** Injected at build time from package.json (esbuild and Vitest both define it). */
export const VERSION: string = __CALC_VERSION__;

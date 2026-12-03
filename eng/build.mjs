// Bundles src/ into dist/calc.cjs: a single dependency-free file that is both the npm package's
// executable and the input for the standalone binaries (eng/build-binary.mjs).
import { build } from 'esbuild';
import { readFileSync } from 'node:fs';

const { version } = JSON.parse(readFileSync(new URL('../package.json', import.meta.url), 'utf8'));

await build({
  entryPoints: ['src/main.ts'],
  outfile: 'dist/calc.cjs',
  bundle: true,
  platform: 'node',
  format: 'cjs',
  target: 'node20',
  // Not minified: the shipped file stays readable and auditable.
  minify: false,
  legalComments: 'none',
  banner: { js: `// calc ${version} — https://github.com/sirforce/calc-cli — MIT License` },
  define: { __CALC_VERSION__: JSON.stringify(version) },
  logLevel: 'warning',
});
console.error(`built dist/calc.cjs (calc ${version})`);

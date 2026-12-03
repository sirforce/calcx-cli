// Builds a standalone calc executable for the current platform with Node's single-executable-application
// support (node --build-sea): the Node runtime plus dist/calc.cjs, no Node install needed to run it.
//
//   node eng/build-binary.mjs [output-dir]      (run `npm run build` first)
//
// The release workflow runs this on each target OS/architecture. On macOS the result is ad-hoc signed;
// eng/sign-macos.sh re-signs it with a Developer ID for distribution.
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const outDir = resolve(process.argv[2] ?? 'dist/bin');
const exe = join(outDir, process.platform === 'win32' ? 'calc.exe' : 'calc');
if (!existsSync('dist/calc.cjs')) throw new Error('dist/calc.cjs is missing: run `npm run build` first');
mkdirSync(outDir, { recursive: true });

const config = join(outDir, 'sea-config.json');
writeFileSync(
  config,
  JSON.stringify({
    main: resolve('dist/calc.cjs'),
    output: exe,
    disableExperimentalSEAWarning: true,
    // Code cache and snapshots tie the blob to one exact build; leave them off for reproducibility.
    useCodeCache: false,
    useSnapshot: false,
  }),
);
execFileSync(process.execPath, ['--build-sea', config], { stdio: 'inherit' });

if (process.platform === 'darwin') {
  // Injecting the app invalidates the Node binary's signature; macOS won't run an unsigned arm64 binary.
  execFileSync('codesign', ['--sign', '-', '--force', exe], { stdio: 'inherit' });
}
console.log(`built ${exe}`);

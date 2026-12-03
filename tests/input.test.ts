import { mkdtempSync, mkdirSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';
import { CalcError, ExitCode } from '../src/core/errors.js';
import { detectFormat, parseCsvRows, parseNumbers, parseNumberToken, readInput } from '../src/input/numbers.js';

const fails = (fn: () => unknown, code: number, message?: RegExp): void => {
  let error: unknown;
  try {
    fn();
  } catch (e) {
    error = e;
  }
  expect(error).toBeInstanceOf(CalcError);
  expect((error as CalcError).exitCode).toBe(code);
  if (message) expect((error as CalcError).message).toMatch(message);
};

describe('parseNumberToken', () => {
  it.each([
    ['42', 42],
    ['-3.5', -3.5],
    ['+7', 7],
    ['.25', 0.25],
    ['1e3', 1000],
    ['1_000', 1000],
    ['0x1F', 31],
    ['0b101', 5],
    ['0o17', 15],
    ['-0xff', -255],
  ])('%s', (s, n) => expect(parseNumberToken(s)).toBe(n));

  it.each(['', '12abc', 'abc', '1,5', '1.2.3', 'NaN', 'Infinity', '1e999', '__1', '1_', '--1', '0x'])('rejects %j', (s) => {
    expect(parseNumberToken(s)).toBeUndefined();
  });
});

describe('text', () => {
  it('splits on whitespace, commas and semicolons, skipping blank lines and # comments', () => {
    expect(parseNumbers('1 2\t3\n\n# note\n4,5;6\r\n', 'in')).toEqual([1, 2, 3, 4, 5, 6]);
  });

  it('uses a custom delimiter', () => {
    expect(parseNumbers('1|2|3', 'in', { delimiter: '|' })).toEqual([1, 2, 3]);
  });

  it('reports the location of bad values, or skips them', () => {
    fails(() => parseNumbers('1 2\n3 four', 'in'), ExitCode.Input, /'four' at line 2, item 2/);
    expect(parseNumbers('1 2\n3 four', 'in', { skipInvalid: true })).toEqual([1, 2, 3]);
  });
});

describe('CSV', () => {
  it('parses RFC 4180 quoting', () => {
    expect(parseCsvRows('a,"b, c","say ""hi"""\n1,"2\n3",4\n', ',')).toEqual([
      ['a', 'b, c', 'say "hi"'],
      ['1', '2\n3', '4'],
    ]);
  });

  it('rejects an unterminated quote', () => fails(() => parseCsvRows('a,"b\n', ','), ExitCode.Input, /unterminated/));

  const csv = 'item,qty,price\napple,3,0.5\n"pear, green",2,0.75\nplum,,1\n';

  it('selects a column by name (case-insensitive fallback)', () => {
    expect(parseNumbers(csv, 'f', { format: 'csv', column: 'price' })).toEqual([0.5, 0.75, 1]);
    expect(parseNumbers(csv, 'f', { format: 'csv', column: 'PRICE' })).toEqual([0.5, 0.75, 1]);
  });

  it('selects a column by 1-based number and skips empty cells', () => {
    expect(parseNumbers(csv, 'f', { format: 'csv', column: '2' })).toEqual([3, 2]);
  });

  it('asks which column when several are numeric', () => {
    fails(() => parseNumbers(csv, 'f', { format: 'csv' }), ExitCode.Usage, /several numeric columns/);
  });

  it('uses the only numeric column automatically', () => {
    expect(parseNumbers('name,score\na,1\nb,2\n', 'f', { format: 'csv' })).toEqual([1, 2]);
    expect(parseNumbers('5\n6\n', 'f', { format: 'csv' })).toEqual([5, 6]);
  });

  it('reports unknown columns with the available ones', () => {
    fails(() => parseNumbers(csv, 'f', { format: 'csv', column: 'cost' }), ExitCode.Usage, /no column 'cost'/);
  });

  it('reads TSV', () => {
    expect(parseNumbers('a\tb\n1\t2\n3\t4\n', 'f', { format: 'tsv', column: 'b' })).toEqual([2, 4]);
  });
});

describe('JSON', () => {
  it('reads an array of numbers (and numeric strings)', () => {
    expect(parseNumbers('[1, 2.5, "3"]', 'f', { format: 'json' })).toEqual([1, 2.5, 3]);
  });

  it('reads a field from an array of objects, including nested fields', () => {
    const json = '[{"a":{"b":1}},{"a":{"b":2}},{"a":{}}]';
    expect(parseNumbers(json, 'f', { format: 'json', field: 'a.b' })).toEqual([1, 2]);
  });

  it('reads an array inside an object', () => {
    expect(parseNumbers('{"values":[4,5]}', 'f', { format: 'json', field: 'values' })).toEqual([4, 5]);
  });

  it('reads only own properties (never the prototype chain)', () => {
    expect(parseNumbers('[{"x":1},{}]', 'f', { format: 'json', field: 'constructor' })).toEqual([]);
    expect(parseNumbers('[{"x":1}]', 'f', { format: 'json', field: 'toString' })).toEqual([]);
    // JSON.parse makes "__proto__" an ordinary own key, so it is plain data.
    expect(parseNumbers('[{"__proto__":{"y":2}}]', 'f', { format: 'json', field: '__proto__.y' })).toEqual([2]);
  });

  it('needs --field for objects', () => fails(() => parseNumbers('[{"a":1}]', 'f', { format: 'json' }), ExitCode.Usage, /--field/));
  it('rejects invalid JSON', () => fails(() => parseNumbers('[1,', 'f', { format: 'json' }), ExitCode.Input, /not valid JSON/));
  it('rejects non-arrays', () => fails(() => parseNumbers('{"a":1}', 'f', { format: 'json' }), ExitCode.Input, /array/));
  it('rejects non-numeric values unless skipped', () => {
    fails(() => parseNumbers('[1, true]', 'f', { format: 'json' }), ExitCode.Input, /index 1/);
    expect(parseNumbers('[1, true, null, "x"]', 'f', { format: 'json', skipInvalid: true })).toEqual([1]);
  });

  it('reads JSON Lines', () => {
    expect(parseNumbers('{"v":1}\n\n{"v":2}\n', 'f', { format: 'jsonl', field: 'v' })).toEqual([1, 2]);
    fails(() => parseNumbers('{"v":1}\n{oops\n', 'f', { format: 'jsonl', field: 'v' }), ExitCode.Input, /line 2/);
  });
});

describe('files', () => {
  const dir = mkdtempSync(join(tmpdir(), 'calc-input-'));
  const noStdin = async (): Promise<string> => '';

  it('detects the format from the extension', () => {
    expect(['a.csv', 'a.TSV', 'a.json', 'a.jsonl', 'a.ndjson', 'a.txt', 'a'].map(detectFormat)).toEqual([
      'csv',
      'tsv',
      'json',
      'jsonl',
      'jsonl',
      'text',
      'text',
    ]);
  });

  it('reads a file and strips a UTF-8 BOM', async () => {
    const path = join(dir, 'bom.txt');
    writeFileSync(path, '\uFEFF1 2 3');
    expect(await readInput(path, noStdin)).toBe('1 2 3');
  });

  it('rejects binary files', async () => {
    const path = join(dir, 'bin.dat');
    writeFileSync(path, Buffer.from([1, 0, 2]));
    await expect(readInput(path, noStdin)).rejects.toThrow(/binary/);
  });

  it('rejects directories and missing files with exit code 3', async () => {
    const sub = join(dir, 'sub');
    mkdirSync(sub);
    await expect(readInput(sub, noStdin)).rejects.toMatchObject({ exitCode: ExitCode.Input });
    await expect(readInput(join(dir, 'missing'), noStdin)).rejects.toMatchObject({ exitCode: ExitCode.Input, message: /not found/ });
  });

  it("reads stdin for '-'", async () => {
    expect(await readInput('-', async () => '7')).toBe('7');
  });
});

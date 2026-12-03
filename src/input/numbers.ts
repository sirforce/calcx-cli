/**
 * Reading numbers from files and stdin: plain text, CSV/TSV, JSON and JSON Lines. Input is data, never code:
 * values are parsed with a strict number grammar, not evaluated as expressions.
 */
import { closeSync, fstatSync, openSync, readSync } from 'node:fs';
import { inputError, limitError, Limits, usageError } from '../core/errors.js';

export type InputFormat = 'text' | 'csv' | 'tsv' | 'json' | 'jsonl';
export const INPUT_FORMATS: readonly InputFormat[] = ['text', 'csv', 'tsv', 'json', 'jsonl'];

export interface InputOptions {
  format?: InputFormat;
  /** CSV/TSV column: a header name or a 1-based number. */
  column?: string;
  /** JSON field for arrays of objects; dots reach into nested objects (price.amount). */
  field?: string;
  /** Text delimiter; default is any run of whitespace, commas or semicolons. */
  delimiter?: string;
  /** Skip values that aren't numbers instead of failing. */
  skipInvalid?: boolean;
}

const NUMBER = /^[+-]?(?:(?:\d[\d_]*)?\.?\d[\d_]*(?:[eE][+-]?\d+)?|0[xX][0-9a-fA-F_]+|0[bB][01_]+|0[oO][0-7_]+)$/;

/** Strictly parses one numeric token: "12abc", "1,5" or "" are not numbers. */
export function parseNumberToken(token: string): number | undefined {
  const t = token.trim();
  if (!NUMBER.test(t) || /__|_$|^[+-]?_/.test(t)) return undefined;
  const sign = t.startsWith('-') ? -1 : 1;
  const body = t.replace(/^[+-]/, '').replace(/_/g, '');
  const v = /^0[xXbBoO]/.test(body) ? Number(body.slice(0, 2).toLowerCase() + body.slice(2)) : Number(body);
  return Number.isFinite(v) ? sign * v : undefined;
}

/** Reads a whole file (or fd 0 for "-") with a size cap. Refuses directories and other non-regular files except pipes/TTYs. */
export async function readInput(path: string, readStdin: () => Promise<string>): Promise<string> {
  if (path === '-') return readStdin();
  let fd: number;
  try {
    fd = openSync(path, 'r');
  } catch (e) {
    const code = (e as NodeJS.ErrnoException).code;
    if (code === 'ENOENT') throw inputError(`File not found: ${path}`);
    if (code === 'EACCES' || code === 'EPERM') throw inputError(`Permission denied: ${path}`);
    if (code === 'EISDIR') throw inputError(`${path} is a directory`);
    throw inputError(`Can't open ${path}: ${(e as Error).message}`);
  }
  try {
    const st = fstatSync(fd);
    if (st.isDirectory()) throw inputError(`${path} is a directory`);
    if (st.isFile() && st.size > Limits.inputBytes) throw limitError(`${path} is larger than ${Limits.inputBytes / 1024 / 1024} MiB`);
    const chunks: Buffer[] = [];
    let total = 0;
    const buffer = Buffer.alloc(1 << 16);
    for (;;) {
      const n = readSync(fd, buffer, 0, buffer.length, null);
      if (n === 0) break;
      total += n;
      if (total > Limits.inputBytes) throw limitError(`${path} is larger than ${Limits.inputBytes / 1024 / 1024} MiB`);
      chunks.push(Buffer.from(buffer.subarray(0, n)));
    }
    return decode(Buffer.concat(chunks), path);
  } finally {
    closeSync(fd);
  }
}

/** Decodes UTF-8 (dropping a BOM). Rejects binary data early with a clear message. */
export function decode(bytes: Buffer, name: string): string {
  if (bytes.includes(0)) throw inputError(`${name} looks like a binary file, not text`);
  return bytes.toString('utf8').replace(/^\uFEFF/, '');
}

export function detectFormat(path: string): InputFormat {
  const lower = path.toLowerCase();
  if (lower.endsWith('.csv')) return 'csv';
  if (lower.endsWith('.tsv') || lower.endsWith('.tab')) return 'tsv';
  if (lower.endsWith('.json')) return 'json';
  if (lower.endsWith('.jsonl') || lower.endsWith('.ndjson')) return 'jsonl';
  return 'text';
}

class Collector {
  readonly values: number[] = [];
  constructor(
    private readonly name: string,
    private readonly skipInvalid: boolean,
  ) {}

  add(token: string, where: string): void {
    const v = parseNumberToken(token);
    if (v === undefined) {
      if (this.skipInvalid) return;
      const shown = token.length > 40 ? `${token.slice(0, 40)}…` : token;
      throw inputError(
        `${this.name}: '${shown}' at ${where} is not a number`,
        'Pass --skip-invalid to ignore values that are not numbers.',
      );
    }
    this.push(v);
  }

  push(v: number): void {
    if (this.values.length >= Limits.inputValues) {
      throw limitError(`${this.name} has more than ${Limits.inputValues.toLocaleString('en-US')} numbers`);
    }
    this.values.push(v);
  }
}

function parseText(content: string, name: string, opts: InputOptions): number[] {
  const out = new Collector(name, !!opts.skipInvalid);
  const split = opts.delimiter === undefined ? /[\s,;]+/ : opts.delimiter;
  content.split(/\r?\n/).forEach((line, i) => {
    const trimmed = line.trim();
    if (trimmed === '' || trimmed.startsWith('#')) return;
    trimmed.split(split).forEach((token, j) => {
      if (token.trim() !== '') out.add(token, `line ${i + 1}${j > 0 ? `, item ${j + 1}` : ''}`);
    });
  });
  return out.values;
}

/** RFC 4180 CSV: quoted fields, doubled quotes, separators and newlines inside quotes, CRLF. */
export function parseCsvRows(content: string, separator: string): string[][] {
  const rows: string[][] = [];
  let row: string[] = [];
  let field = '';
  let quoted = false;
  let i = 0;
  const endField = (): void => {
    row.push(field);
    field = '';
  };
  const endRow = (): void => {
    endField();
    if (!(row.length === 1 && row[0].trim() === '')) rows.push(row);
    row = [];
  };
  while (i < content.length) {
    const c = content[i];
    if (quoted) {
      if (c === '"') {
        if (content[i + 1] === '"') {
          field += '"';
          i += 2;
          continue;
        }
        quoted = false;
      } else field += c;
      i++;
      continue;
    }
    if (c === '"' && field.trim() === '') {
      quoted = true;
      field = '';
    } else if (c === separator) endField();
    else if (c === '\n') endRow();
    else if (c !== '\r') field += c;
    i++;
  }
  if (quoted) throw inputError('The CSV has an unterminated quoted field');
  if (field !== '' || row.length > 0) endRow();
  return rows;
}

function parseCsv(content: string, name: string, opts: InputOptions, separator: string): number[] {
  const rows = parseCsvRows(content, separator);
  if (rows.length === 0) return [];
  const header = rows[0];
  const headerIsText = header.some((cell) => cell.trim() !== '' && parseNumberToken(cell) === undefined);
  let index: number;
  let start = headerIsText ? 1 : 0;

  if (opts.column !== undefined && /^\d+$/.test(opts.column)) {
    index = Number(opts.column) - 1;
    if (index < 0) throw usageError('--column numbers start at 1');
  } else if (opts.column !== undefined) {
    index = header.findIndex((cell) => cell.trim() === opts.column);
    if (index === -1) index = header.findIndex((cell) => cell.trim().toLowerCase() === opts.column!.toLowerCase());
    if (index === -1) {
      throw usageError(`${name} has no column '${opts.column}'`, `Columns: ${header.map((h) => h.trim()).join(', ')}`);
    }
    start = 1;
  } else {
    // The first column whose first data cell is a number.
    const first = rows[start] ?? [];
    index = first.findIndex((cell) => parseNumberToken(cell) !== undefined);
    if (index === -1) throw inputError(`${name}: no numeric column found`, 'Choose one with --column <name or number>.');
    if (header.length > 1 && rows[start].length > 1 && first.filter((c) => parseNumberToken(c) !== undefined).length > 1) {
      // Several numeric columns: picking one silently would be a guess. Ask.
      throw usageError(
        `${name} has several numeric columns`,
        `Choose one with --column <name or number>${headerIsText ? `: ${header.map((h) => h.trim()).join(', ')}` : ''}.`,
      );
    }
  }

  const out = new Collector(name, !!opts.skipInvalid);
  for (let r = start; r < rows.length; r++) {
    const cell = rows[r][index];
    if (cell === undefined || cell.trim() === '') continue; // missing value
    out.add(cell, `row ${r + 1}, column ${index + 1}`);
  }
  return out.values;
}

function pick(item: unknown, path: string[]): unknown {
  let v = item;
  for (const key of path) {
    if (v === null || typeof v !== 'object' || Array.isArray(v) || !Object.hasOwn(v, key)) return undefined;
    v = (v as Record<string, unknown>)[key];
  }
  return v;
}

function addJsonValue(out: Collector, v: unknown, where: string, opts: InputOptions, path: string[] | undefined): void {
  if (v !== null && typeof v === 'object' && !Array.isArray(v)) {
    if (!path) throw usageError('The JSON holds objects; choose a numeric field with --field <name>');
    v = pick(v, path);
    if (v === undefined || v === null) return; // missing field
  }
  if (typeof v === 'number') out.push(v);
  else if (typeof v === 'string') out.add(v, where);
  else if (!opts.skipInvalid) {
    throw inputError(`The value at ${where} is not a number`, 'Pass --skip-invalid to ignore values that are not numbers.');
  }
}

function parseJson(content: string, name: string, opts: InputOptions): number[] {
  let data: unknown;
  try {
    data = JSON.parse(content);
  } catch (e) {
    throw inputError(`${name} is not valid JSON: ${(e as Error).message}`);
  }
  const path = opts.field?.split('.');
  // { "values": [...] } with --field values: use that array.
  if (!Array.isArray(data) && path) {
    const inner = pick(data, path);
    if (Array.isArray(inner)) {
      data = inner;
      opts = { ...opts, field: undefined };
    }
  }
  if (!Array.isArray(data)) throw inputError(`${name}: expected a JSON array of numbers or objects`);
  const out = new Collector(name, !!opts.skipInvalid);
  data.forEach((v, i) => addJsonValue(out, v, `index ${i}`, opts, opts.field?.split('.')));
  return out.values;
}

function parseJsonLines(content: string, name: string, opts: InputOptions): number[] {
  const out = new Collector(name, !!opts.skipInvalid);
  content.split(/\r?\n/).forEach((line, i) => {
    if (line.trim() === '') return;
    let v: unknown;
    try {
      v = JSON.parse(line);
    } catch {
      throw inputError(`${name}: line ${i + 1} is not valid JSON`);
    }
    addJsonValue(out, v, `line ${i + 1}`, opts, opts.field?.split('.'));
  });
  return out.values;
}

/** Extracts the numbers from input content in the given format. */
export function parseNumbers(content: string, name: string, opts: InputOptions = {}): number[] {
  const format = opts.format ?? 'text';
  switch (format) {
    case 'csv':
      return parseCsv(content, name, opts, opts.delimiter ?? ',');
    case 'tsv':
      return parseCsv(content, name, opts, opts.delimiter ?? '\t');
    case 'json':
      return parseJson(content, name, opts);
    case 'jsonl':
      return parseJsonLines(content, name, opts);
    default:
      return parseText(content, name, opts);
  }
}

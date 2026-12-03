import { usageError } from '../core/errors.js';
import { INPUT_FORMATS } from '../input/numbers.js';
import { COMMANDS, findOperation, OPERATIONS } from '../ops/index.js';
import { CATEGORIES } from '../ops/types.js';
import { UNITS } from '../units.js';
import { OPTIONS, OUTPUT_MODES } from './args.js';
import { splitWords } from './words.js';

// Each script asks calc itself for candidates (calc __complete "<line up to the cursor>"), so completion
// always matches the installed version. Candidates are treated strictly as data: quoted, never evaluated.
const BASH = `# calc bash completion. Add to ~/.bashrc:  eval "$(calc completion bash)"
_calc_complete() {
  local line="\${COMP_LINE:0:COMP_POINT}" candidate
  COMPREPLY=()
  while IFS= read -r candidate; do
    [[ -n "$candidate" ]] && COMPREPLY+=("$(printf '%q' "$candidate")")
  done < <(calc __complete "$line" 2>/dev/null)
}
complete -o default -F _calc_complete calc
`;

const ZSH = `#compdef calc
# calc zsh completion. Add to ~/.zshrc:  eval "$(calc completion zsh)"
# Or save it as _calc in a directory on $fpath (Homebrew does this) and zsh loads it on demand.
_calc_complete() {
  local -a candidates
  candidates=("\${(@f)$(calc __complete "\${BUFFER[1,CURSOR]}" 2>/dev/null)}")
  candidates=(\${candidates:#})
  if (( \${#candidates} )); then
    compadd -Q -- "\${(@q)candidates}"
  else
    _files
  fi
}
if [[ "\${funcstack[1]}" == _calc ]]; then
  _calc_complete "$@"
else
  (( $+functions[compdef] )) || { autoload -Uz compinit && compinit }
  compdef _calc_complete calc
fi
`;

const FISH = `# calc fish completion. Add to ~/.config/fish/config.fish:  calc completion fish | source
complete -c calc -a '(calc __complete (commandline -cp) 2>/dev/null | string escape)'
`;

const PWSH = `# calc PowerShell completion. Add to $PROFILE:  calc completion pwsh | Out-String | Invoke-Expression
Register-ArgumentCompleter -Native -CommandName calc -ScriptBlock {
    param($wordToComplete, $commandAst, $cursorPosition)
    $text = $commandAst.Extent.Text
    $length = [Math]::Min([Math]::Max($cursorPosition - $commandAst.Extent.StartOffset, 0), $text.Length)
    $line = $text.Substring(0, $length)
    if ($cursorPosition -gt $commandAst.Extent.EndOffset) { $line += ' ' }
    calc __complete $line 2>$null | ForEach-Object {
        $quoted = if ($_ -match '[\\s''"\`$;&|(){}<>@#,]') { "'" + ($_ -replace "'", "''") + "'" } else { $_ }
        [System.Management.Automation.CompletionResult]::new($quoted, $_, 'ParameterValue', $_)
    }
}
`;

export function completionScript(shell: string): string {
  switch (shell.toLowerCase()) {
    case 'bash':
      return BASH;
    case 'zsh':
      return ZSH;
    case 'fish':
      return FISH;
    case 'pwsh':
    case 'powershell':
      return PWSH;
  }
  throw usageError(`Unknown shell '${shell}'`, 'Supported: bash, zsh, fish, pwsh');
}

const VALUE_CHOICES: Record<string, readonly string[]> = {
  output: OUTPUT_MODES,
  'input-format': INPUT_FORMATS,
  format: INPUT_FORMATS,
  base: ['2', '8', '10', '16', '36'],
  precision: ['0', '2', '4', '6', '10'],
};

const UNIT_NAMES = [...new Set(UNITS.flatMap((u) => [u.name, ...u.aliases]))].sort();

/** Candidates for the last word of a partial command line (used by the shell completion scripts). */
export function complete(line: string): string[] {
  const words = splitWords(line);
  if (words[0] && /(^|[\\/])calc(\.exe)?$/i.test(words[0])) words.shift();
  const current = /\s$/.test(line) || line === '' ? '' : (words.pop() ?? '');
  const valueOptions = new Set(OPTIONS.filter((o) => o.value).flatMap((o) => [`--${o.long}`, ...(o.short ? [`-${o.short}`] : [])]));

  const prev = words[words.length - 1];
  if (prev && valueOptions.has(prev)) {
    const spec = OPTIONS.find((o) => `--${o.long}` === prev || `-${o.short}` === prev)!;
    return filter(VALUE_CHOICES[spec.long] ?? [], current);
  }

  const positionals: string[] = [];
  for (let i = 0; i < words.length; i++) {
    if (valueOptions.has(words[i])) i++;
    else if (!/^-[^\d.]/.test(words[i]) || words[i] === '-') positionals.push(words[i]);
  }
  const op = positionals[0] ? findOperation(positionals[0]) : undefined;

  if (current.startsWith('-') && !/^-[\d.]/.test(current)) {
    const globals = OPTIONS.filter((o) => !o.hidden).map((o) => `--${o.long}`);
    const own = (op?.flags ?? []).flatMap((f) => [`--${f.name}`, ...(f.aliases ?? []).map((a) => `--${a}`)]);
    return filter([...own, ...globals], current);
  }

  if (positionals.length === 0) {
    return filter([...OPERATIONS.map((o) => o.name), ...COMMANDS.filter((c) => c !== 'batch')], current);
  }
  const first = positionals[0].toLowerCase();
  if (positionals.length === 1) {
    if (first === 'help') return filter([...OPERATIONS.map((o) => o.name), 'expressions', 'scripting', 'units', 'options'], current);
    if (first === 'completion') return filter(['bash', 'zsh', 'fish', 'pwsh'], current);
    if (first === 'units') return filter([...new Set(UNITS.map((u) => u.category))], current);
    if (first === 'list') {
      return filter(
        CATEGORIES.map((c) => c.split(/[ &]/)[0].toLowerCase()),
        current,
      );
    }
    if (first === 'batch') {
      return filter(
        OPERATIONS.map((o) => o.name),
        current,
      );
    }
  }
  if (!op) return [];
  const index = positionals.length - 1;
  if (op.name === 'convert' && (index === 1 || index === 2 || index === 3)) return filter(UNIT_NAMES, current);
  const param = op.params[Math.min(index, op.params.length - 1)];
  return filter(param?.choices ?? [], current);
}

const filter = (candidates: readonly string[], prefix: string): string[] => candidates.filter((c) => c.startsWith(prefix));

using CalcX.Core;
using CalcX.Operations;

namespace CalcX.Cli;

/// <summary>
/// <c>calcx completion &lt;shell&gt;</c>. Each script asks calcx itself for candidates
/// (<c>calcx __complete "&lt;line up to the cursor&gt;"</c>), so completion always matches the installed version.
/// Candidates are treated strictly as data: quoted, never evaluated.
/// </summary>
public static class Completion
{
    private const string Bash = """
        # calcx bash completion. Add to ~/.bashrc:  eval "$(calcx completion bash)"
        _calcx_complete() {
          local line="${COMP_LINE:0:COMP_POINT}" candidate
          COMPREPLY=()
          while IFS= read -r candidate; do
            [[ -n "$candidate" ]] && COMPREPLY+=("$(printf '%q' "$candidate")")
          done < <(calcx __complete "$line" 2>/dev/null)
        }
        complete -o default -F _calcx_complete calcx

        """;

    private const string Zsh = """
        #compdef calcx
        # calcx zsh completion. Add to ~/.zshrc:  eval "$(calcx completion zsh)"
        # Or save it as _calcx in a directory on $fpath (Homebrew does this) and zsh loads it on demand.
        _calcx_complete() {
          local -a candidates
          candidates=("${(@f)$(calcx __complete "${BUFFER[1,CURSOR]}" 2>/dev/null)}")
          candidates=(${candidates:#})
          if (( ${#candidates} )); then
            compadd -Q -- "${(@q)candidates}"
          else
            _files
          fi
        }
        if [[ "${funcstack[1]}" == _calcx ]]; then
          _calcx_complete "$@"
        else
          (( $+functions[compdef] )) || { autoload -Uz compinit && compinit }
          compdef _calcx_complete calcx
        fi

        """;

    private const string Fish = """
        # calcx fish completion. Add to ~/.config/fish/config.fish:  calcx completion fish | source
        complete -c calcx -a '(calcx __complete (commandline -cp) 2>/dev/null | string escape)'

        """;

    private const string PowerShell = """
        # calcx PowerShell completion. Add to $PROFILE:  calcx completion pwsh | Out-String | Invoke-Expression
        Register-ArgumentCompleter -Native -CommandName calcx -ScriptBlock {
            param($wordToComplete, $commandAst, $cursorPosition)
            $text = $commandAst.Extent.Text
            $length = [Math]::Min([Math]::Max($cursorPosition - $commandAst.Extent.StartOffset, 0), $text.Length)
            $line = $text.Substring(0, $length)
            if ($cursorPosition -gt $commandAst.Extent.EndOffset) { $line += ' ' }
            calcx __complete $line 2>$null | ForEach-Object {
                $quoted = if ($_ -match '[\s''"`$;&|(){}<>@#,]') { "'" + ($_ -replace "'", "''") + "'" } else { $_ }
                [System.Management.Automation.CompletionResult]::new($quoted, $_, 'ParameterValue', $_)
            }
        }

        """;

    public static string Script(string shell) => shell.ToLowerInvariant() switch
    {
        "bash" => Bash,
        "zsh" => Zsh,
        "fish" => Fish,
        "pwsh" or "powershell" => PowerShell,
        _ => throw CalcException.Usage($"Unknown shell '{shell}'", "Supported: bash, zsh, fish, pwsh (or powershell)"),
    };

    private static readonly Dictionary<string, string[]> ValueChoices = new(StringComparer.Ordinal)
    {
        ["output"] = ["auto", "text", "raw", "json"],
        ["input-format"] = ["text", "csv", "tsv", "json", "jsonl"],
        ["format"] = ["text", "csv", "tsv", "json", "jsonl"],
        ["base"] = ["2", "8", "10", "16", "36"],
        ["bits"] = ["8", "16", "32", "64"],
        ["precision"] = ["0", "2", "4", "6", "10"],
    };

    private static IEnumerable<string> Filter(IEnumerable<string> candidates, string prefix) =>
        candidates.Where(c => c.StartsWith(prefix, StringComparison.Ordinal));

    /// <summary>Candidates for the last word of a partial command line.</summary>
    public static List<string> Complete(string line)
    {
        var words = Words.Split(line);
        if (words.Count > 0 && Path.GetFileNameWithoutExtension(words[0]).Equals("calcx", StringComparison.OrdinalIgnoreCase))
        {
            words.RemoveAt(0);
        }
        var current = line.Length == 0 || char.IsWhiteSpace(line[^1]) ? "" : words.Count > 0 ? words[^1] : "";
        if (current.Length > 0)
        {
            words.RemoveAt(words.Count - 1);
        }
        var valueOptions = Args.Specs.Where(o => o.Value is not null).ToList();
        OptionSpec? ValueOption(string word) =>
            valueOptions.FirstOrDefault(o => word == $"--{o.Long}" || (o.Short is { } c && word == $"-{c}"));

        // --output=<value>
        if (current.StartsWith("--", StringComparison.Ordinal) && current.Contains('=', StringComparison.Ordinal))
        {
            var name = current[2..current.IndexOf('=', StringComparison.Ordinal)];
            var prefix = current[..(current.IndexOf('=', StringComparison.Ordinal) + 1)];
            return [.. Filter(ValueChoices.GetValueOrDefault(name) ?? [], current[prefix.Length..]).Select(v => prefix + v)];
        }
        if (words.Count > 0 && ValueOption(words[^1]) is { } spec)
        {
            return [.. Filter(ValueChoices.GetValueOrDefault(spec.Long) ?? [], current)];
        }

        var positionals = new List<string>();
        for (var i = 0; i < words.Count; i++)
        {
            if (ValueOption(words[i]) is not null)
            {
                i++;
            }
            else if (!words[i].StartsWith('-') || words[i] == "-" || Args.IsNegativeNumber(words[i]))
            {
                positionals.Add(words[i]);
            }
        }
        var op = positionals.Count > 0 ? Registry.Find(positionals[0]) : null;

        if (current.StartsWith('-') && !Args.IsNegativeNumber(current))
        {
            var own = (op?.Flags ?? []).SelectMany(f => f.Aliases.Prepend(f.Name)).Select(n => "--" + n);
            var globals = Args.Specs.Where(o => !o.Hidden).Select(o => "--" + o.Long);
            return [.. Filter(own.Concat(globals), current)];
        }

        if (positionals.Count == 0)
        {
            return [.. Filter(Registry.Operations.Select(o => o.Name).Concat(Registry.Commands.Where(c => c != "batch")), current)];
        }
        var first = positionals[0].ToLowerInvariant();
        if (positionals.Count == 1)
        {
            switch (first)
            {
                case "help":
                    return [.. Filter(Registry.Operations.Select(o => o.Name).Concat(["expressions", "scripting", "windows", "units", "options"]), current)];
                case "completion":
                    return [.. Filter(["bash", "zsh", "fish", "pwsh", "powershell"], current)];
                case "units":
                    return [.. Filter(Enum.GetValues<UnitCategory>().Select(c => c.ToString().ToLowerInvariant()), current)];
                case "list":
                    return [.. Filter(Enum.GetValues<Category>().Select(c => Operation.CategoryName(c).Split(' ')[0].ToLowerInvariant()), current)];
                case "batch":
                    return [.. Filter(Registry.Operations.Select(o => o.Name), current)];
            }
        }
        if (op is null)
        {
            return [];
        }
        var index = positionals.Count - 1;
        if (op.Name == "convert" && index is >= 1 and <= 3)
        {
            return [.. Filter(Units.Names, current)];
        }
        var param = op.Params.Count == 0 ? null : op.Params[Math.Min(index, op.Params.Count - 1)];
        return [.. Filter(param?.Choices ?? [], current)];
    }
}

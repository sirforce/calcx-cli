#!/usr/bin/env bash
# End-to-end checks of a built calcx in real processes: pipes, exit codes, streaming, a slow writer, a closed pipe.
#
#   eng/smoke-test.sh dist/bin/calcx
set -uo pipefail

calcx="${1:?usage: eng/smoke-test.sh <path to calcx>}"
export NO_COLOR=1
failures=0
version="$(sed -n 's:.*<VersionPrefix>\(.*\)</VersionPrefix>.*:\1:p' "$(dirname "$0")/../Directory.Build.props")"

check() { # check <name> <expected stdout> <expected exit code> -- <command…>
  local name="$1" expected="$2" code="$3"
  shift 4
  local out status
  out="$("$@" 2>/dev/null)"
  status=$?
  if [[ "$out" == "$expected" && "$status" == "$code" ]]; then
    echo "✓ $name"
  else
    echo "✗ $name: got exit $status, stdout $(printf '%q' "$out")"
    failures=$((failures + 1))
  fi
}

check "version"           "calcx $version"            0 -- "$calcx" --version
check "expression"        "14"                       0 -- "$calcx" "2 * (3 + 4)"
check "exact integers"    "18446744073709551616"     0 -- "$calcx" 2^64
check "operation"         "62.1371192237334"         0 -- "$calcx" convert 100 km mi
check "stdin list"        "10"                       0 -- bash -c "printf '1 2 3\n4\n' | '$calcx' sum"
check "stdin each"        $'2\n3'                    0 -- bash -c "printf '4\n9\n' | '$calcx' sqrt"
check "placeholder"       "100"                      0 -- bash -c "echo 212 | '$calcx' convert - F C"
check "line placeholders" $'5\n10'                   0 -- bash -c "printf '3 4\n6 8\n' | '$calcx' distance 0 0 - -"
check "script"            $'16\n8'                   0 -- bash -c "printf 'x = 4\nx^2\nans/2\n' | '$calcx'"
check "raw when piped"    $'2\n3\n5\n7'              0 -- "$calcx" primes 10
check "json"              '{"result":"15511210043330985984000000"}' 0 -- "$calcx" -o json factorial 25
check "check true"        ""                         0 -- "$calcx" --check "3 > 2"
check "check false"       ""                         1 -- "$calcx" --check "3 < 2"
check "check error"       ""                         2 -- "$calcx" --check "1/0"
check "calculation error" ""                         1 -- "$calcx" 1/0
check "usage error"       ""                         2 -- "$calcx" nosuchop 1
check "missing file"      ""                         2 -- "$calcx" sum -i no-such-file.txt
check "input error"       ""                         3 -- bash -c "echo 'abc' | '$calcx' sum"
check "limit"             ""                         4 -- "$calcx" factorial 1000000
check "empty sum"         "0"                        0 -- bash -c "printf '' | '$calcx' sum"
check "while-read loop"   $'2\n2'                    0 -- bash -c "printf 'a\nb\n' | while read -r _; do '$calcx' sqrt 4; done"

# Native AOT only (the JIT build used by dotnet test doesn't show these; QA round 2): a caught exception must not
# corrupt the caller's floating-point registers (FpGuard), so bounds and roots come out right.
if [[ "$("$calcx" root "1/sqrt(x) - 5" -0.5 0.5 2>&1 >/dev/null)" == "calcx: f is undefined at -0.5" ]]; then echo "✓ AOT: FP registers after a caught exception"; else echo "✗ AOT: FP registers after a caught exception"; failures=$((failures + 1)); fi
check "AOT: Colebrook root from 0.5" "0.02373573085191" 0 -- "$calcx" root "1/sqrt(f) + 2*log10(0.00015/0.1/3.7 + 2.51/(1e5*sqrt(f)))" 0.5
check "derivative at small x" "3e-20"                0 -- "$calcx" derivative "x^3" 1e-10
check "map per CSV row"   $'1.5\n1.5'                0 -- bash -c "printf 'qty,price\n3,0.5\n2,0.75\n' | '$calcx' map 'qty * price' --input-format csv"
check "unit prefix case"  ""                         2 -- "$calcx" convert 1 mpa Pa
check "user function exact" "1152921504606846975"    0 -- "$calcx" "mask(b) = (1 << b) - 1; mask(60)"
check "recursion bounded" ""                         4 -- "$calcx" "f(x) = if(x < 1, 1, f(x-1) + f(x-1)); f(60)"

# A full disk or file-size limit is an error (exit 3), not a quiet truncation (Unix: ulimit -f).
if [[ "$(uname -s)" != MINGW* && "$(uname -s)" != MSYS* ]]; then
  limited="$(mktemp)"
  status="$(bash -c "trap '' XFSZ; ulimit -f 8; '$calcx' primes 1000000 > '$limited' 2>/dev/null; echo \$?")"
  rm -f "$limited"
  if [[ "$status" == "3" ]]; then echo "✓ write failure"; else echo "✗ write failure: exit $status"; failures=$((failures + 1)); fi
fi

# Output to a file behaves like echo's: appends with >>, and shares the file offset with other commands
# (QA round 3, R3-CLI-1: positioned writes overwrote earlier output).
out="$(mktemp)"
( "$calcx" 1+1; echo mid; "$calcx" 2+2 ) > "$out" 2>&1
if [[ "$(cat "$out")" == $'2\nmid\n4' ]]; then echo "✓ shared file offset"; else echo "✗ shared file offset: $(cat "$out" | tr '\n' '|')"; failures=$((failures + 1)); fi
echo pre > "$out"; "$calcx" 5+5 >> "$out"; "$calcx" 1/0 >> "$out" 2>&1
if [[ "$(cat "$out")" == $'pre\n10\ncalcx: Division by zero' ]]; then echo "✓ append"; else echo "✗ append: $(cat "$out" | tr '\n' '|')"; failures=$((failures + 1)); fi
rm -f "$out"
# A closed stdout or stdin is an error on Unix. On Windows a process started with a closed handle gets a null
# stream instead (output discarded, input empty), which .NET can't tell apart: see docs/known-limitations.md.
if [[ "$(uname -s)" != MINGW* && "$(uname -s)" != MSYS* ]]; then
  check "closed stdout"     ""                         3 -- bash -c "'$calcx' 1+1 >&-"
  check "closed stdin"      ""                         3 -- bash -c "'$calcx' sum <&-"
fi
check "smooth derivative" "32.74"                    0 -- "$calcx" derivative "x^2" 16.37
check "no false root"     ""                         1 -- "$calcx" root "exp(-x)" 0
check "closed stderr"     ""                         1 -- bash -c "'$calcx' 1/0 2>&-"

# On a terminal, nothing but the result: no keypad-mode escape sequences (macOS and Linux have script(1)).
if [[ "$(uname -s)" == Darwin ]] && command -v script >/dev/null; then
  raw="$( (sleep 0.3) | script -q /dev/null "$calcx" 2+2 | od -An -c | tr -d ' \n')"
  if [[ "$raw" == '4\r\n' ]]; then echo "✓ no terminal escapes"; else echo "✗ no terminal escapes: $raw"; failures=$((failures + 1)); fi
fi

# stderr carries the message, prefixed with calcx:
if [[ "$("$calcx" 1/0 2>&1 >/dev/null)" == "calcx: Division by zero" ]]; then echo "✓ stderr message"; else echo "✗ stderr message"; failures=$((failures + 1)); fi

# QA round 5, on the native binary (catches in calculus and special functions run through FpGuard there).
check "every statement"   $'2\n3'                    0 -- "$calcx" "sqrt(4); sqrt(9)"
check "argument continues" "115"                     0 -- "$calcx" $'100\n+ 20\n- 5'
check "script continues"  "122170"                   0 -- bash -c "printf 'mf = 25600 +\n 96570\nmf\n' | '$calcx'"
check "even root"         "2"                        0 -- "$calcx" root "(x-2)^4" 1
check "small root"        "1e-20"                    0 -- "$calcx" root "x^2 - 1e-40" 1
check "multiple root"     "0"                        0 -- "$calcx" root "1 - cos(x)" 0.5
check "pchisq huge df"    "0.50000000594708"         0 -- "$calcx" "pchisq(1e15, 1e15)"
check "number headers"    "60"                       0 -- bash -c "printf 'subj,2023,2024\n1,10,20\n2,30,40\n' | '$calcx' sum --column 3 --header"
check "skip-invalid NA"   $'2\nNA\n3'               0 -- bash -c "printf '4\nfoo\n9\n' | '$calcx' sqrt --skip-invalid"
check "exact abs"         "12345678901234567891"     0 -- "$calcx" abs -12345678901234567891

# QA round 6, on the native binary.
check "tool first row"    "448"                      0 -- bash -c "printf '296 assets\n100 2024\n52 2025\n' | '$calcx' sum --column 1"
check "large-x slope"     "-7.05366419"              0 -- "$calcx" derivative "7000*cos(2*pi*x/5400)" 3.15e7
check "limit at inf"      "3"                        0 -- "$calcx" limit "(3*x+2)/(x+7)" inf
check "near-miss root"    ""                         1 -- "$calcx" root "cosh(x) - 1 + 1e-20" 1
check "NA round trip"     $'NA\n1.4142135623731'     0 -- bash -c "printf 'NA\n4\n' | '$calcx' sqrt | '$calcx' sqrt"
check "qchisq huge df"    "99476988.8668338"         0 -- "$calcx" "qchisq(1e-300, 1e8)"

# QA round 7, on the native binary.
check "limit plateau"     "5"                        0 -- "$calcx" limit "5 + 1e9/x" inf
check "limit cancel"      "0.041667"                 0 -- "$calcx" limit "(cos(x)-1+x^2/2)/x^4" 0
check "far root"          "2000000.715128"           0 -- "$calcx" root "sin(x)" 2e6
check "staircase root"    ""                         1 -- "$calcx" root "cosh(x) - 1 - 1e-20" 1e-9   # lost in rounding: refused (R8)
check "noisy limit"       "2.7182818"                0 -- "$calcx" limit "(1+3/x)^(x/3)" inf
check "kink nearby"       "1998.998"                 0 -- "$calcx" derivative "abs(x - 1000) + x^2" 999.999
check "ambiguous header"  ""                         2 -- bash -c "printf 'AHU-1,TBD,1.5\nAHU-2,2400,2.0\n' > \"\${TMPDIR:-/tmp}/calcx-amb.csv\"; '$calcx' sum -i \"\${TMPDIR:-/tmp}/calcx-amb.csv\" --column 3"
check "check NA"          ""                         1 -- bash -c "printf 'NA\n' | '$calcx' --check sqrt"
check "map NA"            $'1\nNA\n9'               0 -- bash -c "printf '1\nNA\n3\n' | '$calcx' map 'x^2'"

# A writer that's slow to start: stdin must be read as a stream.
check "slow writer"       "2.5"                      0 -- bash -c "(sleep 0.3; printf '1 2 '; sleep 0.3; printf '3 4\n') | '$calcx' mean"

# Results stream as input arrives: the first result appears before the input ends.
begin=$SECONDS
first="$( (echo 4; sleep 2; echo 9) | "$calcx" sqrt | { read -r line; echo "$line $((SECONDS - begin))"; } )"
if [[ "${first%% *}" == "2" && "${first##* }" -lt 2 ]]; then echo "✓ streaming"; else echo "✗ streaming: $first"; failures=$((failures + 1)); fi

# A reader that closes early (calcx … | head -1): the first line, and nothing on stderr.
errors="$(mktemp)"
head_out="$("$calcx" primes 10000000 2>"$errors" | head -1)"
if [[ "$head_out" == "2" && ! -s "$errors" ]]; then echo "✓ closed pipe"; else echo "✗ closed pipe: $(cat "$errors")"; failures=$((failures + 1)); fi
rm -f "$errors"

# Startup time: 20 calls in well under a second each.
start=$(date +%s)
for _ in $(seq 20); do "$calcx" "1+1" >/dev/null; done
elapsed=$(( $(date +%s) - start ))
if (( elapsed <= 4 )); then echo "✓ startup (20 calls in ${elapsed}s)"; else echo "✗ startup: 20 calls took ${elapsed}s"; failures=$((failures + 1)); fi

if (( failures > 0 )); then
  echo
  echo "$failures smoke test(s) failed"
  exit 1
fi
echo
echo "All smoke tests passed"

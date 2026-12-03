#!/usr/bin/env python3
"""Performance metrics for a built calcx binary (Native AOT), as part of the QA process.

    python3 eng/qa/benchmark.py dist/bin/calcx [--out dist/qa] [--baseline eng/qa/baseline-osx-arm64.json]
                                [--runs 200] [--quick]

Measures, for each workload: wall-clock latency (min, p50, p95, p99, max over many runs), peak memory (max RSS)
and, for data workloads, throughput. Records the binary size and the environment, compares start-up with bc,
awk and python3 on the same machine, and optionally flags regressions against a baseline. Writes
metrics-<version>-<rid>.json and .md. Standard library only, so it runs anywhere calcx is tested.
"""
import argparse
import re
import datetime
import json
import os
import pathlib
import platform
import shutil
import statistics
import subprocess
import sys
import tempfile
import time

ROOT = pathlib.Path(__file__).resolve().parents[2]


def percentile(values, p):
    s = sorted(values)
    h = (len(s) - 1) * p / 100
    lo = int(h)
    return s[lo] if lo + 1 >= len(s) else s[lo] + (h - lo) * (s[lo + 1] - s[lo])


def rss_bytes(ru_maxrss):
    """ru_maxrss is bytes on macOS and KiB on Linux."""
    return ru_maxrss if sys.platform == "darwin" else ru_maxrss * 1024


def run_once(argv, stdin_path=None):
    """Runs one process; returns (seconds, exit code, stdout text, stderr text, peak RSS bytes of that process)."""
    with tempfile.TemporaryFile() as out, tempfile.TemporaryFile() as err:
        stdin = open(stdin_path, "rb") if stdin_path else subprocess.DEVNULL
        try:
            start = time.perf_counter()
            proc = subprocess.Popen(argv, stdin=stdin, stdout=out, stderr=err)
            if hasattr(os, "wait4"):
                _, status, usage = os.wait4(proc.pid, 0)
                proc.returncode = os.waitstatus_to_exitcode(status)
                peak = rss_bytes(usage.ru_maxrss)
            else:  # Windows: no per-process rusage
                proc.wait()
                peak = 0
            elapsed = time.perf_counter() - start
        finally:
            if stdin_path:
                stdin.close()
        out.seek(0)
        err.seek(0)
        return elapsed, proc.returncode, out.read().decode(), err.read().decode(), peak


def measure(name, argv, runs, stdin_path=None, expect=None, items=None):
    """Runs argv repeatedly; returns latency statistics in milliseconds, peak RSS and throughput."""
    times = []
    peaks = []
    output = None
    for _ in range(runs):
        elapsed, code, out, err, peak = run_once(argv, stdin_path)
        if code != 0:
            raise SystemExit(f"{name}: exit {code}: {err[:300]}")
        output = out.strip()
        if expect is not None and output.splitlines()[-1:] != [expect] and output != expect:
            raise SystemExit(f"{name}: unexpected output {output[:200]!r}, expected {expect!r}")
        times.append(elapsed * 1000)
        peaks.append(peak)
    result = {
        "name": name,
        # Data files live in a temporary folder; record them by name, so no local path ends up in the metrics.
        "command": re.sub(r"\S*/calcx-bench-[^/\s]+/", "", " ".join(argv[1:])) + (f" < {pathlib.Path(stdin_path).name}" if stdin_path else ""),
        "runs": runs,
        "ms": {
            "min": round(min(times), 2),
            "p50": round(percentile(times, 50), 2),
            "p95": round(percentile(times, 95), 2),
            "p99": round(percentile(times, 99), 2),
            "max": round(max(times), 2),
            "mean": round(statistics.fmean(times), 2),
        },
        "peak_rss_mib": round(max(peaks) / 1024 / 1024, 1) if max(peaks) else None,
    }
    if items:
        result["throughput_per_s"] = round(items / (percentile(times, 50) / 1000))
    return result


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("calcx")
    ap.add_argument("--out", default=str(ROOT / "dist" / "qa"))
    ap.add_argument("--baseline")
    ap.add_argument("--runs", type=int, default=200, help="runs for start-up workloads")
    ap.add_argument("--quick", action="store_true", help="fewer runs and smaller data (CI)")
    ap.add_argument("--tolerance", type=float, default=0.5, help="allowed p50 regression vs baseline (0.5 = +50%%)")
    args = ap.parse_args()

    calcx = str(pathlib.Path(args.calcx).resolve())
    version = subprocess.run([calcx, "--version"], capture_output=True, text=True).stdout.strip().split()[-1]
    rid = subprocess.run(["dotnet", "--info"], capture_output=True, text=True).stdout if shutil.which("dotnet") else ""
    rid = next((line.split(":", 1)[1].strip() for line in rid.splitlines() if line.strip().startswith("RID:")), f"{sys.platform}-{platform.machine()}")
    commit = subprocess.run(["git", "-C", str(ROOT), "rev-parse", "--short", "HEAD"], capture_output=True, text=True).stdout.strip()

    quick = args.quick
    startup_runs = 30 if quick else args.runs
    heavy_runs = 3 if quick else 10
    n_values = 100_000 if quick else 1_000_000
    n_lines = 10_000 if quick else 100_000

    tmp = pathlib.Path(tempfile.mkdtemp(prefix="calcx-bench-"))
    numbers = tmp / "numbers.txt"
    numbers.write_text("\n".join(str((i * 7919) % 100_003 / 7) for i in range(n_values)) + "\n")
    csv = tmp / "data.csv"
    csv.write_text("id,name,price\n" + "\n".join(f"{i},item{i},{(i % 997) / 4}" for i in range(n_values)) + "\n")
    json_file = tmp / "data.json"
    json_file.write_text(json.dumps([{"v": (i % 1009) / 3} for i in range(n_values // 4)]))
    lines = tmp / "lines.txt"
    lines.write_text("\n".join(str(i + 1) for i in range(n_lines)) + "\n")
    script = tmp / "script.calcx"
    script.write_text("\n".join(f"x{i % 50} = {i} * 1.5; sqrt(x{i % 50}) + {i}^2" for i in range(n_lines)) + "\n")

    workloads = [
        # name, argv, runs, stdin, expected last line, items for throughput
        ("startup: --version", [calcx, "--version"], startup_runs, None, f"calcx {version}", None),
        ("expression", [calcx, "2 * (3 + 4) / sqrt(2)"], startup_runs, None, None, None),
        ("exact integer 2^1000", [calcx, "2^1000 % 1000007"], startup_runs, None, None, None),
        ("operation: pmt", [calcx, "pmt", "250000", "0.065/12", "360", "-p", "2"], startup_runs, None, "1580.17", None),
        ("unit conversion", [calcx, "convert", "100", "km", "mi"], startup_runs, None, "62.1371192237334", None),
        ("factorial 10000 (35,660 digits)", [calcx, "factorial", "10000"], heavy_runs, None, None, None),
        ("factor 2^64+1", [calcx, "factor", "2^64+1", "-o", "text"], heavy_runs, None, "274177, 67280421310721", None),
        ("isprime 2^521-1 (Mersenne)", [calcx, "isprime", "2^521-1"], heavy_runs, None, "true", None),
        ("primes up to 10^7 (sieve)", [calcx, "count", "-"], heavy_runs, None, None, None),
        ("integrate exp(-x^2)", [calcx, "integrate", "exp(-x^2)", "-10", "10"], heavy_runs, None, "1.77245385091", None),
        ("root of Colebrook-like f", [calcx, "root", "1/sqrt(x) + 2*log10(2.51/(1e5*sqrt(x)))", "0.02"], heavy_runs, None, None, None),
        (f"stats over {n_values:,} numbers (stdin)", [calcx, "stats", "-o", "json"], heavy_runs, str(numbers), None, n_values),
        (f"sum of {n_values:,} numbers (stdin)", [calcx, "sum"], heavy_runs, str(numbers), None, n_values),
        (f"CSV column sum, {n_values:,} rows", [calcx, "sum", "-i", str(csv), "--column", "price"], heavy_runs, None, None, n_values),
        (f"JSON field mean, {n_values // 4:,} objects", [calcx, "mean", "-i", str(json_file), "--field", "v"], heavy_runs, None, None, n_values // 4),
        (f"per-number sqrt, {n_lines:,} lines (streaming)", [calcx, "sqrt"], heavy_runs, str(lines), None, n_lines),
        (f"script, {n_lines:,} statement lines", [calcx, "-f", str(script)], heavy_runs, None, None, n_lines),
    ]
    # The sieve workload pipes primes into count; run it through a shell for the pipe.
    sieve_cmd = ["/bin/sh", "-c", f"'{calcx}' primes 10000000 | '{calcx}' count"]

    results = []
    for name, argv, runs, stdin_path, expect, items in workloads:
        if name.startswith("primes up to") and not os.path.exists("/bin/sh"):
            continue
        if name.startswith("primes up to"):
            r = measure(name, sieve_cmd, runs, expect="664579")
            r["command"] = "primes 10000000 | calcx count"
        else:
            r = measure(name, argv, runs, stdin_path, expect, items)
        results.append(r)
        tp = f"  {r['throughput_per_s']:,}/s" if "throughput_per_s" in r else ""
        rss = f"  {r['peak_rss_mib']:>6} MiB" if r["peak_rss_mib"] else ""
        print(f"{name:<48} p50 {r['ms']['p50']:>9} ms  p95 {r['ms']['p95']:>9} ms{rss}{tp}", flush=True)

    # Start-up of familiar tools on the same machine, for context.
    references = []
    for name, argv in [("bc", ["/bin/sh", "-c", "echo '2*(3+4)' | bc -l"]), ("awk", ["awk", "BEGIN{print 2*(3+4)}"]), ("python3", [sys.executable, "-c", "print(2*(3+4))"])]:
        if shutil.which(argv[0]) or os.path.exists(argv[0]):
            references.append(measure(f"reference: {name}", argv, startup_runs))

    size = os.path.getsize(calcx)
    report = {
        "calcx_version": version,
        "commit": commit,
        "rid": rid,
        "date": datetime.datetime.now(datetime.timezone.utc).isoformat(timespec="seconds"),
        "machine": {"os": platform.platform(), "cpu": platform.processor() or platform.machine(), "python": platform.python_version()},
        "binary": {"path": args.calcx, "bytes": size, "mib": round(size / 1024 / 1024, 2)},
        "quick": quick,
        "workloads": results,
        "references": references,
    }

    regressions = []
    if args.baseline and pathlib.Path(args.baseline).exists():
        base = {w["name"]: w for w in json.loads(pathlib.Path(args.baseline).read_text())["workloads"]}
        for w in results:
            b = base.get(w["name"])
            if b and b["ms"]["p50"] > 0:
                change = w["ms"]["p50"] / b["ms"]["p50"] - 1
                w["vs_baseline_p50"] = round(change, 3)
                if change > args.tolerance and w["ms"]["p50"] - b["ms"]["p50"] > 5:
                    regressions.append(f"{w['name']}: p50 {b['ms']['p50']} → {w['ms']['p50']} ms ({change:+.0%})")
        report["regressions"] = regressions

    out = pathlib.Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    stem = f"metrics-{version}-{rid}"
    (out / f"{stem}.json").write_text(json.dumps(report, indent=2) + "\n")

    md = [f"# calcx {version} performance ({rid})", "",
          f"Commit `{commit}`, {report['date']}, {report['machine']['os']}. Binary: {report['binary']['mib']} MiB "
          f"(Native AOT). {'Quick run (CI).' if quick else ''}", "",
          "| Workload | Runs | p50 ms | p95 ms | p99 ms | max ms | Peak RSS MiB | Throughput/s |",
          "|---|---:|---:|---:|---:|---:|---:|---:|"]
    for w in results + references:
        tp = f"{w['throughput_per_s']:,}" if "throughput_per_s" in w else ""
        md.append(f"| {w['name']} | {w['runs']} | {w['ms']['p50']} | {w['ms']['p95']} | {w['ms']['p99']} | {w['ms']['max']} | {w['peak_rss_mib'] or ''} | {tp} |")
    if args.baseline:
        md += ["", "Regressions vs baseline: " + ("none" if not regressions else "; ".join(regressions))]
    (out / f"{stem}.md").write_text("\n".join(md) + "\n")
    print(f"\nwrote {out / (stem + '.json')} and .md")
    shutil.rmtree(tmp, ignore_errors=True)
    if regressions:
        print("REGRESSIONS:\n  " + "\n  ".join(regressions))
        sys.exit(1)


if __name__ == "__main__":
    main()

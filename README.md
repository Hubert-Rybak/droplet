<p align="center">
  <a href="https://github.com/Hubert-Rybak/droplet/raw/refs/heads/master/media/droplet.mp4">
    <img src="media/header.webp" width="100%" alt="Droplet — .NET coverage for CI">
  </a>
</p>

<p align="center">
  <a href="https://github.com/Hubert-Rybak/droplet/actions/workflows/ci.yml"><img src="https://github.com/Hubert-Rybak/droplet/actions/workflows/ci.yml/badge.svg?branch=master" alt="CI"></a>
  <a href="https://blood-lang.org"><img src="https://img.shields.io/badge/Blood-0.0.27-dc233e" alt="Blood 0.0.27"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-555" alt="MIT license"></a>
</p>

<p align="center">
  <a href="https://github.com/Hubert-Rybak/droplet/raw/refs/heads/master/media/droplet.mp4"><b>▶ Demo with sound (MP4)</b></a> · 40 seconds ·
  <a href="#quick-start">Quick start</a> ·
  <a href="#ci">CI</a> ·
  <a href="#benchmarks">Benchmarks</a>
</p>

**Droplet** is a command-line alternative to Coverlet for prebuilt .NET tests. It reports line and branch coverage, writes Cobertura XML and fails the job when coverage falls below your thresholds. No project edits, MSBuild targets or test collector packages are required.

Droplet instruments a private copy of your build output. Two jobs can measure the same binaries at once, and a killed job leaves the originals untouched.

> **Early release** · Linux x64 with glibc and .NET 8. Use IL assemblies with matching portable or embedded PDBs. See [coverage semantics](#what-counts-as-covered) before moving an existing gate.

<details>
<summary>Watch the 40-second demo here without sound</summary>

![A branch gate fails at 50%, then passes at 100% after adding a negative input. The film shows the shared hit map and two measured CLI comparisons.](media/demo.webp)

[Download the full video with sound](https://github.com/Hubert-Rybak/droplet/raw/refs/heads/master/media/droplet.mp4) · [Text version](media/demo.md)

</details>

## Quick start

Download **droplet-linux-x64** from a [successful CI run](https://github.com/Hubert-Rybak/droplet/actions/workflows/ci.yml?query=branch%3Amaster+is%3Asuccess). Unzip the artifact, then run these commands inside the extracted folder. Keep `droplet` and `droplet-il` together.

```bash
sha256sum -c droplet-linux-x64.tar.gz.sha256
mkdir -p "$HOME/.local/opt/droplet"
tar -xzf droplet-linux-x64.tar.gz -C "$HOME/.local/opt/droplet"
export PATH="$HOME/.local/opt/droplet:$PATH"
droplet --version
```

With the repository’s .NET 8.0.428 SDK on your path, try the [included xUnit suite](tests/Suite) from the repository root.

```bash
dotnet build tests/Suite -c Release
droplet tests/Suite/bin/Release/net8.0/Suite.dll --include Ledger.dll --show-missing
```

```text
Ledger.dll  tests/Ledger/Quote.cs
  missed lines: 8, 12
  branches at: 7 (1/2 taken)
droplet   lines 2/4 (50%)   branches 1/2 (50%)   coverage.cobertura.xml
```

The test calls [`Quote.Price(4)`](tests/Ledger/Quote.cs#L5-L12). It covers the normal return and misses the exception for a negative count. The other missed line belongs to an unused method.

## CI

After your build, point Droplet at the **test DLL** and select the **product DLLs** beside it. The default command is `dotnet vstest @target`. This example assumes Droplet is installed on the runner.

```yaml
- name: Test with coverage
  run: |
    droplet tests/Store.Tests/bin/Release/net8.0/Store.Tests.dll \
      --include Store.dll --include Pricing.dll \
      --min-line 85 --min-branch 75 --show-missing \
      --output artifacts/coverage.cobertura.xml

- uses: actions/upload-artifact@v4
  if: always()
  with:
    name: coverage
    path: artifacts/coverage.cobertura.xml
    if-no-files-found: warn
```

Run in a clean workspace or use a unique output path per job. A failed setup leaves any older report in place. Droplet writes a fresh report atomically after the test process exits, including when tests fail.

| Result | Exit status |
| --- | --- |
| Tests and coverage gates pass | `0` |
| Tests fail | Original test process status, even if a gate also fails |
| Invalid arguments, instrumentation error, report error or no lines hit after successful tests | `2` |
| Coverage below a requested minimum | `3` |

### Custom runners

Pass a command after `--` with a standalone `@target`. Droplet replaces it with the absolute path to the staged DLL and passes the remaining arguments directly. The working directory stays the same. Wait for all test processes to finish before your command returns.

```bash
dotnet build tests/Runner -c Release
droplet tests/Runner/bin/Release/net8.0/Runner.dll \
  --include Ledger.dll --min-branch 100 -- dotnet @target negative
```

Remove `negative` to see the branch gate fail with exit status 3. Add it back to cover both outcomes.

| Option | Behavior |
| --- | --- |
| `--include NAME` | Select a DLL by filename. Required and repeatable. |
| `--output PATH` | Write Cobertura XML. Defaults to `coverage.cobertura.xml`. |
| `--source-root PATH` | Strip a PDB document prefix. Defaults to the current directory. Use `/_/` for builds mapped there. |
| `--min-line N`, `--min-branch N` | Minimum integer percentages from 0 to 100 across all selected modules. |
| `--branch-mode MODE` | Use `coverlet` (default) for destination hits or `edge` for direct path probes. |
| `--branch-report PATH` | Also save JSON with one record per reported outcome. Use a separate output path. |
| `--show-missing` | Print missed line ranges and incomplete branch counts by file. |
| `--timings` | Print preparation, command and report times in milliseconds to standard error. |
| `--help`, `--version` | Show usage or the installed version. |

Use `--timings` to investigate a slow CI job. Preparation includes framework discovery, copying the build output and rewriting IL. Command time includes the test runner and its children. Report time includes aggregation, report writing and the coverage gates. The three intervals exclude CLI startup and final cleanup.

## Benchmarks

### Five open-source .NET test suites

Droplet 0.2.0 and Coverlet Console 6.0.4 agreed on **12,190 executable lines and 13,387 branch outcomes** across 345 source files. The audit compared individual hits and misses, including each branch’s original IL offsets and path. VSTest reported 5,580 passes and five skips in each configuration.

| Project | Passed | Lines | Branches | Plain | Droplet | Coverlet | Time vs Coverlet |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| [GuardClauses](https://github.com/ardalis/GuardClauses/tree/ad43aa02babf3bc8aee8efc2258f5ad3571c8ec5) | 957 | 167/408 | 230/246 | 3.98 s | 4.21 s | 5.01 s | -15.8% |
| [FluentValidation](https://github.com/FluentValidation/FluentValidation/tree/c8c6400fa2f467d65669b78804613d44066c1c33) | 927 | 3,812/4,062 | 5,504/7,705 | 10.47 s | 12.34 s | 13.87 s | -11.0% |
| [MoreLINQ](https://github.com/morelinq/MoreLINQ/tree/9e8073d8b502fbc91697d3cdb25b97a23d71a6c4) | 2,364 | 2,472/3,286 | 2,334/2,838 | 9.55 s | 11.02 s | 14.63 s | -24.7% |
| [AutoMapper](https://github.com/AutoMapper/AutoMapper/tree/f13753466880413af7e4b2f642240ee06514544a) | 1,177 | 3,600/3,811 | 2,049/2,234 | 8.99 s | 11.70 s | 12.32 s | -5.0% |
| [MediatR](https://github.com/jbogard/MediatR/tree/fb309026775ef953a64fb5339d074426c1ad2c37) | 155 | 560/623 | 274/364 | 28.06 s | 28.50 s | 28.83 s | -1.1% |

Line and branch counts show covered / total for **both** collectors. Times are medians of 12 runs on a shared Linux x64 worker with .NET 8.0.34. Plain runs use `dotnet vstest` without coverage. A negative change means Droplet took less wall time. Every timed report was checked for matching totals, source-line hits and per-line branch counts.

Droplet took less time in 11 of 12 MoreLINQ rounds and 9 of 12 rounds each on GuardClauses and FluentValidation. **AutoMapper and MediatR had no clear winner.** Despite the lower medians, Droplet finished sooner in only 4 of 12 AutoMapper rounds and 6 of 12 MediatR rounds.

Both collectors wrote Cobertura XML. Coverlet used `--single-hit` to match Droplet’s binary hits. The suites ran unfiltered. MediatR ran serially to isolate shared test settings. AutoMapper needed a Linux build-script fix to locate its API reference DLL.

[Reproduce the comparison](benchmarks/real) · [Raw timings](benchmarks/real/results.csv) · [Coverage audit](benchmarks/real/audit.json) · [Pinned revisions](benchmarks/real/projects.json)

<details>
<summary>See all 180 timings and the spread across runs</summary>

![Elapsed time by project and tool, with one dot per run and a vertical marker for the median](benchmarks/real/timings.svg)

[Interquartile ranges and paired comparisons](benchmarks/real#variation-between-runs)

</details>

<details>
<summary>Original startup and synthetic benchmarks · Droplet 0.1.0</summary>

Median wall time across nine measured runs per tool. Both collectors wrote Cobertura reports and matched the expected line and branch totals on every run.

| Workload | Plain | Droplet | Coverlet | Time saved vs Coverlet |
| --- | ---: | ---: | ---: | ---: |
| startup | 94.2 ms | 759.6 ms | 1,214.0 ms | 37.4% |
| 20M calls | 177.9 ms | 984.5 ms | 1,728.7 ms | 43.1% |
| 1000 methods | 99.4 ms | 615.2 ms | 1,478.2 ms | 58.4% |
| xUnit | 2,993.3 ms | 3,824.3 ms | 4,241.2 ms | 9.8% |

Measured on a shared Linux x64 worker with .NET 8.0.34 and Coverlet Console 6.0.4. Plain runs omit coverage. Times include process startup, staging where applicable, execution, reporting and cleanup. The runner was noisy, especially for xUnit. Compare tools within a row and measure your own suite before assuming a speedup.

[Methodology and reproduction](benchmarks/README.md) · [Raw timings](benchmarks/results.csv) · [Harness](benchmarks/run.py)

</details>

## What counts as covered?

- **Lines.** Each visible PDB sequence point contributes its inclusive line range. Overlapping ranges count once per assembly, document and line. A strictly nested statement has its own hit, so evaluating a switch expression leaves unselected arms uncovered.
- **Branches.** A conditional jump has two outcomes. A switch has one per table slot plus the default. By default, Droplet follows Coverlet’s destination-based accounting. If several paths reach one instruction, reaching it credits each of them. Use `--branch-mode edge` to count only the paths actually taken. This can change the denominator and the result of a CI gate.
- **Gates.** Counts are compared before rounding. A module set with no branches satisfies the branch gate. A successful command with no line hits returns a tool error to catch runs that bypassed the staged binaries.
- **Exclusions.** Droplet recognizes `ExcludeFromCodeCoverage` on assemblies, types, methods and properties. Explicitly selecting an excluded assembly is an error.

For example, consider `(text ?? fallback ?? "").Length`. With a non-null `text`, both jumps share the destination that reads `Length`. The [regression test](tests/Decisions/Prices.cs#L8) records **2/4** outcomes in the default mode and **1/4** in edge mode.

Use `--branch-report branches.json` to inspect `module`, `file`, `line`, `ordinal`, `offset`, `target`, `path`, `hit` and `listed`. Offsets refer to the original IL within a method. When generated methods share a line, Coverlet can count a branch in the total without listing it on that XML line. These outcomes have `listed: false` and still contribute to the branch gate.

The [Blood CLI](main.blood) manages the run, [reads the probe map](map.blood), [aggregates hits and emits XML](coverage.blood). A [C# adapter](adapter/Program.cs) compiled with Native AOT uses [Mono.Cecil](https://github.com/jbevain/cecil) to rewrite IL. Each probe stores a single byte in a shared memory-mapped file. In the default mode, a line and several branch destinations at the same IL instruction can share one store. The [probe map](adapter/ProbeMap.cs) keeps each reported outcome separate. Parallel processes write the same value, so there is no per-hit lock or shutdown merge.

### Limits

This version targets C# on .NET 8. It reports binary hits and groups Cobertura classes by source document. It omits method coverage and execution frequency. The comparison above covers the listed builds. Other compiler versions, languages, generated code and exclusion patterns can change results. Check your own gates before switching.

Strong-named inputs work on .NET 8 CoreCLR. Droplet keeps the assembly identity and clears the signature flag only in the temporary copy. It does not re-sign instrumented assemblies. Tests that validate signatures or depend on the original assembly location may need adjustment.

Use a dedicated build directory. Droplet copies the directory tree, rejects symlinks, and needs writable temporary storage and Linux `/proc`. ReadyToRun, Native AOT, single-file and mixed-mode targets are outside the supported scope. Run only trusted builds and commands.

## Build from source

Install the [.NET SDK 8.0.428](https://dotnet.microsoft.com/download/dotnet/8.0), Clang 16+ with LLD, the zlib development headers (`zlib1g-dev` on Ubuntu) and [Blood](https://blood-lang.org) 0.0.27. Blood is pre-alpha, so the compiler version matters. The [CI workflow](.github/workflows/ci.yml) verifies the compiler archive against its SHA-256 digest.

```bash
git clone https://github.com/Hubert-Rybak/droplet.git
cd droplet
./build.sh
export PATH="$PWD/dist:$PATH"
droplet --help
```

Only the build needs Blood and Clang. The SDK pin matches the locked Native AOT toolchain. See the [build notes](CONTRIBUTING.md#native-adapter) for the Mono.Cecil linker warning. To [contribute](CONTRIBUTING.md), run the checks below with Python 3.10+ and include a small reproducer for coverage changes.

```bash
blood check
blood lint
blood test
python3 tests/integration.py
```

## License

[MIT](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES) · [SVG logo](media/droplet.svg)

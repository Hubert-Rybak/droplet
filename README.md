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

> **Early release** · Linux x64 with glibc and .NET 8. Use unsigned IL assemblies with matching portable or embedded PDBs. See [coverage semantics](#what-counts-as-covered) before moving an existing gate.

<details>
<summary>Watch the 40-second demo here without sound</summary>

![A branch gate fails at 50%, then passes at 100% after adding a negative input. The film shows the shared hit map and two measured CLI comparisons.](media/demo.webp)

[Download the full video with sound](https://github.com/Hubert-Rybak/droplet/raw/refs/heads/master/media/droplet.mp4) · [Text version](media/demo.md)

</details>

## Quick start

Download **droplet-linux-x64** from a [successful CI run](https://github.com/Hubert-Rybak/droplet/actions/workflows/ci.yml?query=branch%3Amaster+is%3Asuccess). Unzip the artifact, then run these commands inside the extracted folder. Keep the executable and its companion files together.

```bash
sha256sum -c droplet-linux-x64.tar.gz.sha256
mkdir -p "$HOME/.local/opt/droplet"
tar -xzf droplet-linux-x64.tar.gz -C "$HOME/.local/opt/droplet"
export PATH="$HOME/.local/opt/droplet:$PATH"
droplet --version
```

With the .NET 8 SDK on your path, try the [included xUnit suite](tests/Suite) from the repository root.

```bash
dotnet build tests/Suite -c Release
droplet tests/Suite/bin/Release/net8.0/Suite.dll --include Ledger.dll --show-missing
```

```text
Ledger.dll  tests/Ledger/Quote.cs
  missed lines: 8, 12
  branches at: 7 (1/2 taken)
droplet   lines 2/4 (50.0%)   branches 1/2 (50.0%)   coverage.cobertura.xml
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
| `--show-missing` | Print missed line ranges and incomplete branch counts by file. |
| `--help`, `--version` | Show usage or the installed version. |

## Benchmarks

Median wall time across nine measured runs per tool. Both collectors wrote Cobertura reports and matched the expected line and branch totals on every run.

| Workload | Plain | Droplet | Coverlet | Time saved vs Coverlet |
| --- | ---: | ---: | ---: | ---: |
| startup | 94.2 ms | 759.6 ms | 1,214.0 ms | 37.4% |
| 20M calls | 177.9 ms | 984.5 ms | 1,728.7 ms | 43.1% |
| 1000 methods | 99.4 ms | 615.2 ms | 1,478.2 ms | 58.4% |
| xUnit | 2,993.3 ms | 3,824.3 ms | 4,241.2 ms | 9.8% |

Measured on a shared Linux x64 worker with .NET 8.0.34 and Coverlet Console 6.0.4. Plain runs omit coverage. Times include process startup, staging where applicable, execution, reporting and cleanup. The runner was noisy, especially for xUnit. Compare tools within a row and measure your own suite before assuming a speedup.

[Methodology and reproduction](benchmarks/README.md) · [Raw timings](benchmarks/results.csv) · [Harness](benchmarks/run.py)

## What counts as covered?

- **Lines.** Each visible portable PDB sequence point contributes its inclusive line range. Overlapping ranges count once per assembly, document and line. If any covering point runs, the line gets one hit.
- **Branches.** Each conditional IL jump gets a taken and a fall-through probe. A switch gets a probe for each table slot plus the default path. Several outcomes can share a destination. Droplet tracks each separately.
- **Gates.** Counts are compared before rounding. A module set with no branches satisfies the branch gate. A successful command with no line hits returns a tool error to catch runs that bypassed the staged binaries.
- **Exclusions.** Droplet recognizes `ExcludeFromCodeCoverage` on assemblies, types, methods and properties. Explicitly selecting an excluded assembly is an error.

The [Blood CLI](main.blood) manages the run, [reads the probe map](map.blood), [aggregates hits and emits XML](coverage.blood). A [C# adapter](adapter/Program.cs) uses [Mono.Cecil](https://github.com/jbevain/cecil) to rewrite IL. Each probe stores a single byte in a shared memory-mapped file. Parallel processes write the same value, so there is no per-hit lock or shutdown merge.

### Limits

This version targets C# on .NET 8. It reports binary hits and groups Cobertura classes by source document. It does not report method coverage, execution frequency or branch destinations. Optimized code and compiler-generated state machines can produce different totals from Coverlet. Droplet skips common async dispatch, await readiness and filter prologue branches. An IL branch without a visible location uses the preceding visible point or, at method entry, the first visible point.

Use a dedicated build directory. Droplet copies the directory tree, rejects symlinks, and needs writable temporary storage and Linux `/proc`. Strong-named, ReadyToRun, Native AOT, single-file and mixed-mode targets are outside the supported scope. Tests that depend on the original assembly location may need adjustment. Run only trusted builds and commands.

## Build from source

Install the .NET 8.0.4xx SDK, Clang 16+ with LLD, and [Blood](https://blood-lang.org) 0.0.27. Blood is pre-alpha, so the compiler version matters. The [CI workflow](.github/workflows/ci.yml) verifies the compiler archive against its SHA-256 digest.

```bash
git clone https://github.com/Hubert-Rybak/droplet.git
cd droplet
./build.sh
export PATH="$PWD/dist:$PATH"
droplet --help
```

Only the build needs Blood and Clang. To [contribute](CONTRIBUTING.md), run the checks below with Python 3.10+ and include a small reproducer for coverage changes.

```bash
blood check
blood lint
blood test
python3 tests/integration.py
```

## License

[MIT](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES) · [SVG logo](media/droplet.svg)

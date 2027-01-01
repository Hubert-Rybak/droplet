<p align="center">
  <a href="https://github.com/Hubert-Rybak/droplet/raw/refs/heads/master/media/droplet.mp4">
    <img src="media/header.webp" width="100%" alt="Droplet — .NET coverage for CI">
  </a>
</p>

<p align="center">
  <a href="https://github.com/Hubert-Rybak/droplet/actions/workflows/ci.yml"><img src="https://github.com/Hubert-Rybak/droplet/actions/workflows/ci.yml/badge.svg?branch=master" alt="CI"></a>
  <a href="#coverlet-compatibility"><img src="https://img.shields.io/badge/.NET-8%20%7C%2010-512bd4" alt=".NET 8 and 10"></a>
  <a href="https://blood-lang.org"><img src="https://img.shields.io/badge/Blood-0.0.29-dc233e" alt="Blood 0.0.29"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-555" alt="MIT license"></a>
</p>

<p align="center">
  <a href="https://github.com/Hubert-Rybak/droplet/raw/refs/heads/master/media/droplet.mp4"><b>▶ Demo with sound (MP4)</b></a> · 40 seconds ·
  <a href="#quick-start">Quick start</a> ·
  <a href="#ci">CI</a> ·
  <a href="#benchmarks">Benchmarks</a>
</p>

**Droplet** measures line and branch coverage for prebuilt .NET tests. Run it in CI to produce Cobertura XML, print missed lines and fail a build below your thresholds. One Linux x64 CLI covers .NET 8 and .NET 10.

Droplet instruments a private copy of the test output. Concurrent jobs can use the same build, and the original DLLs and symbols stay untouched even if the runner stops.

<details>
<summary>Watch the 40-second demo here without sound</summary>

![A branch gate fails at 50%, then passes at 100% after adding a negative input. The film shows the shared hit map and .NET 10 timings for AutoMapper and MediatR.](media/demo.webp)

[Download the full video with sound](https://github.com/Hubert-Rybak/droplet/raw/refs/heads/master/media/droplet.mp4) · [Text version](media/demo.md)

</details>

## Quick start

Download **droplet-linux-x64** from a [successful CI run](https://github.com/Hubert-Rybak/droplet/actions/workflows/ci.yml?query=branch%3Amaster+is%3Asuccess). Unzip the artifact and run these commands inside it. Keep `droplet` and its native helper `droplet-il` together.

```bash
sha256sum -c droplet-linux-x64.tar.gz.sha256
mkdir -p "$HOME/.local/opt/droplet"
tar -xzf droplet-linux-x64.tar.gz -C "$HOME/.local/opt/droplet"
export PATH="$HOME/.local/opt/droplet:$PATH"
droplet --version
```

With a .NET SDK on `PATH`, pass the **test DLL** first, then name each product DLL beside it. Use the runtime matching the test DLL. A .NET 10 job can run with only .NET 10 installed.

```bash
droplet tests/Store.Tests/bin/Release/net10.0/Store.Tests.dll \
  --include Store.dll --include Pricing.dll --show-missing
```

The default command is `dotnet vstest @target`. Droplet substitutes the staged test DLL. You can use an existing build without adding a package, an MSBuild target or a collector to the project.

### Try it in this repository

```bash
dotnet build tests/net10/Suite -c Release
droplet tests/net10/Suite/bin/Release/net10.0/ModernTests.dll \
  --settings tests/net10/coverage.runsettings
```

```text
droplet   lines 37/43 (86.04%)   branches 20/36 (55.55%)   coverage.cobertura.xml
```

The [example settings](tests/net10/coverage.runsettings) select `Rules.dll`, omit generated code and skip the slow test. [The other tests](tests/net10/Suite/ShippingTests.cs) exercise a conditional, a local function and a catch block. The suite also includes [async iterators, switches and shared source lines](tests/Decisions/Prices.cs).

## CI

After building your tests, add a coverage step and keep the report even when a test or gate fails.

```yaml
- name: Test with coverage
  run: |
    droplet tests/Store.Tests/bin/Release/net10.0/Store.Tests.dll \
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

Use a clean workspace or a unique output path per job. Droplet publishes a fresh report atomically after the test process exits. A setup failure leaves any older report in place.

| Result | Exit status |
| --- | --- |
| Tests and coverage gates pass | `0` |
| Tests fail | Original test process status, even if a gate also fails |
| Invalid arguments, instrumentation error, report error or no lines hit after successful tests | `2` |
| Coverage below a requested minimum | `3` |

### Coverlet compatibility

| Test target | Default with `--include` | Default with `--settings` |
| --- | --- | --- |
| .NET 10 | Coverlet 10.1.1 | Coverlet 10.1.1 |
| .NET 8 | Coverlet 6.0.4 | Coverlet 10.1.1 |

**Using XPlat Code Coverage in CI?** Reuse your `.runsettings` file and pass your Coverlet package version if it differs from the default. The same Droplet binary supports `10.0.0`, `10.0.1`, `10.1.0` and `10.1.1` on both runtimes. Droplet does not need Coverlet installed.

```bash
droplet tests/Store.Tests/bin/Release/net10.0/Store.Tests.dll \
  --settings coverage.runsettings --coverlet-version 10.1.0 \
  --output artifacts/coverage.cobertura.xml
```

Patch versions matter. Coverlet 10.0.1 changed how jumps are counted. Version 10.1.0 filters more compiler-generated branches, including generic delegate caches. Version 10.1.1 keeps local functions when excluding `CompilerGenerated` and removes unreachable branches from the denominator.

- With `--settings`, Droplet discovers managed DLLs beside the test DLL. Repeated `--include` arguments narrow that set. `IncludeTestAssembly` defaults to false.
- The XPlat configuration supports `Include`, `Exclude`, `ExcludeByAttribute`, `ExcludeByFile`, `SkipAutoProps`, `IncludeTestAssembly` and `ExcludeAssembliesWithoutSources` (`MissingAll`, `MissingAny`, `None`). It can resolve deterministic PDB paths using an adjacent Coverlet source-root mapping. For builds without local sources, set `ExcludeAssembliesWithoutSources` to `None`.
- Droplet accepts `Format` and `SingleHit` in shared settings. Its output is always binary hit coverage in Cobertura, with optional branch JSON. Unknown coverage options fail before running tests.
- The default VSTest command applies `RunConfiguration/TestCaseFilter`. Droplet does not launch the collector or forward other VSTest settings. Supply your own test filter and runner arguments after `--` for a custom command.

### Custom runners

Pass a command after `--` with a standalone `@target`. Droplet replaces that argument with the absolute staged path. The working directory stays the same. Wait for every worker before returning from the command.

```bash
droplet tests/Store.Tests/bin/Release/net10.0/Store.Tests.dll \
  --include Store.dll --branch-report artifacts/branches.json \
  -- dotnet vstest @target --TestCaseFilter:Category=Unit --Logger:trx
```

| Option | Behavior |
| --- | --- |
| `--include NAME` | Select a DLL by filename. Repeat for more modules. Required without `--settings`. |
| `--settings FILE` | Apply XPlat selection rules from a `.runsettings` file. |
| `--coverlet-version V` | Select coverage rules for a specific [Coverlet 10 release](#coverlet-compatibility). |
| `--output PATH` | Write Cobertura XML. Defaults to `coverage.cobertura.xml`. |
| `--source-root PATH` | Strip a PDB document prefix. Defaults to the current directory. Use `/_/` for builds mapped there. |
| `--min-line N`, `--min-branch N` | Minimum integer percentages from 0 to 100 across all selected modules. |
| `--branch-mode MODE` | Use `coverlet` (default) or `edge` for direct path probes. Edge mode requires explicit modules and cannot use Coverlet settings or a version override. |
| `--branch-report PATH` | Save JSON with one record per reported outcome. Use a separate output path. |
| `--show-missing` | Print missed line ranges and incomplete branch counts by file. |
| `--timings` | Print preparation, command and report times in milliseconds to standard error. |
| `--help`, `--version` | Show usage or the installed version. |

## Benchmarks

Across five .NET 10 projects, Droplet and Coverlet Console 10.1.1 agreed on **every line and branch outcome**. Both counted **10,650 of 12,252 lines** and **8,244 of 9,770 branches** as covered. Plain VSTest and both coverage tools passed the same 5,601 tests and skipped five.

Droplet’s median wall time was lower on all five suites, by **7.8% on AutoMapper** and **5.5% on MediatR**. MoreLINQ saw the largest reduction, from 10.76 seconds to 7.38 seconds.

| Project | Lines | Branches | Droplet | Coverlet | vs Coverlet |
| --- | ---: | ---: | ---: | ---: | ---: |
| [GuardClauses](https://github.com/ardalis/GuardClauses/tree/ad43aa02babf3bc8aee8efc2258f5ad3571c8ec5) | 167/408 | 214/246 | 3.86 s | 5.48 s | -29.6% |
| [FluentValidation](https://github.com/FluentValidation/FluentValidation/tree/c8c6400fa2f467d65669b78804613d44066c1c33) | 3,812/4,062 | 3,779/4,547 | 10.15 s | 13.13 s | -22.8% |
| [MoreLINQ](https://github.com/morelinq/MoreLINQ/tree/d217ab1e8eac68247650c27e977b767dd66bcab0) | 2,511/3,348 | 2,025/2,445 | 7.38 s | 10.76 s | -31.4% |
| [AutoMapper](https://github.com/AutoMapper/AutoMapper/tree/f13753466880413af7e4b2f642240ee06514544a) | 3,600/3,811 | 1,984/2,204 | 8.75 s | 9.48 s | -7.8% |
| [MediatR](https://github.com/jbogard/MediatR/tree/fb309026775ef953a64fb5339d074426c1ad2c37) | 560/623 | 242/328 | 23.62 s | 24.99 s | -5.5% |

Times are medians of 24 complete CLI runs per tool on a shared Linux x64 host. Each round includes plain VSTest and both coverage tools in a balanced order. A negative percentage means less time than Coverlet. The [full results](benchmarks/real/README.md) include plain test times, variation between runs and the .NET 8 measurements.

<details>
<summary>See every .NET 10 timing sample</summary>

![Elapsed seconds for plain VSTest, Droplet and Coverlet on five projects, with medians marked](benchmarks/real/timings.svg)

</details>

The [compatibility matrix](benchmarks/real/README.md#coverage-across-releases) covers all four Coverlet 10 releases on both frameworks and Coverlet 6.0.4 on .NET 8. MoreLINQ uses an upstream revision with .NET 10 support because its .NET 8 tag does not compile unchanged on .NET 10.

[Coverage audit](benchmarks/real/audit.json) · [Raw timings](benchmarks/real/results.csv) · [Native profiles](benchmarks/real/README.md#native-preparation-profile) · [Small workloads](benchmarks/README.md)

## What counts as covered?

- **Lines** come from visible PDB sequence points. Each assembly, document and line counts once. A nested statement has its own hit, so evaluating a switch expression leaves unselected arms uncovered.
- **Branches** have one outcome per path, including the default switch path. Since 10.0.1, Coverlet can distinguish a jump from ordinary fall-through to the same instruction. Earlier versions can credit both arrivals. Droplet follows the selected rules. Use `--branch-mode edge` to count individual paths directly.
- **Gates** compare counts before rounding. A module set with no branches satisfies the branch gate. A successful command with no line hits returns a tool error to catch runs that bypassed the staged binaries.
- **Exclusions** include `ExcludeFromCodeCoverage` on assemblies, types, methods and properties. Under Coverlet 10 rules, a selected assembly whose members are all filtered out can appear as an empty package. A selection with no visible code fails.

Use `--branch-report branches.json` to inspect `module`, `file`, `line`, `ordinal`, `offset`, `target`, `path`, `hit`, `listed` and `reachable`. Offsets refer to the original IL. A generated method can contribute a branch to totals without owning its source line in Cobertura. These outcomes have `listed: false`. With 10.1.1 rules, unreachable outcomes remain in the JSON with `reachable: false` and count toward neither coverage totals nor thresholds.

### How it works

The [Blood CLI](main.blood) manages the run, [reads the probe map](map.blood) and [turns hits into reports](coverage.blood). The [native C# helper](adapter/Program.cs) uses [Mono.Cecil](https://github.com/jbevain/cecil) to rewrite IL. Each probe writes a byte in a shared memory-mapped file. Repeated hits are idempotent. Separate processes running the staged DLLs contribute to the same report.

### Limits

- Linux x64 with glibc, writable temporary storage and `/proc`. Use a dedicated build directory. Droplet copies the directory tree and rejects symlinks. Run only trusted builds and commands.
- C# on .NET 8 and 10 with matching portable or embedded portable PDBs. ReadyToRun, Native AOT, single-file and mixed-mode **test targets** are outside the supported scope.
- Reports record hit or miss and group Cobertura classes by source document. Droplet omits method coverage and execution frequency. The parity checks cover the listed builds. Other compilers, generated code and filters can change results.
- Strong-named inputs retain their identity on CoreCLR. Droplet clears the signature flag only in the temporary copy. Tests that validate signatures or depend on the original assembly location may need adjustment.

## Build from source

Install the [.NET SDK 10.0.405](https://dotnet.microsoft.com/download/dotnet/10.0), Clang 16+ with LLD, the zlib development headers (`zlib1g-dev` on Ubuntu) and [Blood](https://blood-lang.org). The [package manifest](package.blood) pins [Blood 0.0.29](https://github.com/anomalyco/blood/releases/tag/v0.0.29). [CI](.github/workflows/ci.yml) verifies the compiler archive and builds for a generic x86-64 CPU.

```bash
blood toolchain install 0.0.29
git clone https://github.com/Hubert-Rybak/droplet.git
cd droplet
blood --version
./build.sh
export PATH="$PWD/dist:$PATH"
droplet --help
```

Blood and Clang are build dependencies. The distributed helper is self-contained. See the [build notes](CONTRIBUTING.md#native-adapter) for the Mono.Cecil linker warning and [contributor checks](CONTRIBUTING.md) to compare both target runtimes.

## License

[MIT](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES) · [SVG logo](media/droplet.svg)

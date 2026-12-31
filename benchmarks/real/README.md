# Droplet and Coverlet on five .NET suites

[Timings](results.csv) · [Preparation pairs](preparation.csv) · [Coverage audit](audit.json) · [Revisions](projects.json) · [Runner](run.py) · [Comparator](parity.py)

We ran each prebuilt test DLL with its full set of tests. The four configurations were plain VSTest, [Droplet 0.2.0](https://github.com/Hubert-Rybak/droplet/tree/27f178b21a21b6dfdebe7246d283abf36f44e1f8), [Droplet 0.3.0](https://github.com/Hubert-Rybak/droplet/tree/7a3c846918551c10a094ebf9c7fb1b28c86b48c7) and [Coverlet Console 6.0.4](https://www.nuget.org/packages/coverlet.console/6.0.4). Each collector targeted the same production library. The harness applied no test, class, generated-code or source file filters.

## Results

| Project | Passed | Lines | Branches | Plain | 0.2.0 | 0.3.0 | Coverlet | vs 0.2.0 | vs Coverlet |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| [AutoMapper](https://github.com/AutoMapper/AutoMapper/tree/f13753466880413af7e4b2f642240ee06514544a) | 1,177 | 3,600/3,811 | 2,049/2,234 | 8.71 s | 10.11 s | 8.71 s | 10.42 s | -13.8% | -16.5% |
| [MediatR](https://github.com/jbogard/MediatR/tree/fb309026775ef953a64fb5339d074426c1ad2c37) | 155 | 560/623 | 274/364 | 23.06 s | 24.20 s | 24.35 s | 25.64 s | +0.6% | -5.0% |
| [GuardClauses](https://github.com/ardalis/GuardClauses/tree/ad43aa02babf3bc8aee8efc2258f5ad3571c8ec5) | 957 | 167/408 | 230/246 | 3.25 s | 4.04 s | 3.25 s | 4.34 s | -19.6% | -25.2% |
| [FluentValidation](https://github.com/FluentValidation/FluentValidation/tree/c8c6400fa2f467d65669b78804613d44066c1c33) | 927 | 3,812/4,062 | 5,504/7,705 | 9.42 s | 11.26 s | 10.50 s | 12.89 s | -6.8% | -18.6% |
| [MoreLINQ](https://github.com/morelinq/MoreLINQ/tree/9e8073d8b502fbc91697d3cdb25b97a23d71a6c4) | 2,364 | 2,472/3,286 | 2,334/2,838 | 7.56 s | 10.67 s | 9.61 s | 12.22 s | -9.9% | -21.4% |

Times are medians of 24 complete runs. Each change compares the new median with the reference in that column. Negative values mean Droplet 0.3.0 took less time. The line and branch counts show covered / total across all coverage runs.

**AutoMapper** took 13.8% less time by median than 0.2.0 and 16.5% less than Coverlet. Droplet 0.3.0 was faster in 15 of 24 rounds against the previous version and 17 of 24 against Coverlet.

**MediatR** finished 5.0% faster than Coverlet by median. The paired median difference was smaller at 0.8%. Against 0.2.0, the median rose by 0.15 s even though 0.3.0 won 14 of 24 rounds. The run times overlap enough that we would treat the two Droplet versions as tied on this suite. [Preparation](#staging-and-instrumentation) fell by 84.9%.

![All 480 elapsed times with a vertical marker for each median](timings.svg)

On the other three suites, Droplet 0.3.0 finished ahead of Coverlet in 21 of 24 rounds on GuardClauses, 23 on FluentValidation and 22 on MoreLINQ. All three also had lower medians than 0.2.0.

## Variation between runs

| Project | Plain IQR | 0.2.0 IQR | 0.3.0 IQR | Coverlet IQR | Paired vs 0.2.0 | Paired vs Coverlet |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| [AutoMapper](https://github.com/AutoMapper/AutoMapper/tree/f13753466880413af7e4b2f642240ee06514544a) | 8.34–9.72 s | 9.25–10.67 s | 8.40–9.91 s | 9.71–10.88 s | -12.1% (15/24) | -13.1% (17/24) |
| [MediatR](https://github.com/jbogard/MediatR/tree/fb309026775ef953a64fb5339d074426c1ad2c37) | 21.50–26.77 s | 22.73–28.06 s | 22.57–28.07 s | 23.11–29.36 s | -2.8% (14/24) | -0.8% (14/24) |
| [GuardClauses](https://github.com/ardalis/GuardClauses/tree/ad43aa02babf3bc8aee8efc2258f5ad3571c8ec5) | 2.93–3.81 s | 3.60–4.38 s | 2.94–3.71 s | 4.02–5.15 s | -18.9% (17/24) | -29.2% (21/24) |
| [FluentValidation](https://github.com/FluentValidation/FluentValidation/tree/c8c6400fa2f467d65669b78804613d44066c1c33) | 8.77–10.58 s | 10.21–12.59 s | 9.44–11.85 s | 12.19–14.37 s | -9.7% (15/24) | -22.0% (23/24) |
| [MoreLINQ](https://github.com/morelinq/MoreLINQ/tree/9e8073d8b502fbc91697d3cdb25b97a23d71a6c4) | 7.23–9.35 s | 9.54–12.27 s | 8.42–11.12 s | 11.02–14.33 s | -11.5% (18/24) | -23.8% (22/24) |

The interquartile range (IQR) spans the middle 50% of samples, with inclusive linear interpolation. The last two columns give the median change **within each round** and how often the new version was quicker. For example, each round contributes one value of `100 × (new time / previous time − 1)` to the paired comparison against 0.2.0. Paired changes and changes between medians can differ when a shared worker speeds up or slows down between runs.

## Profiling the coverage process

Samples from `dotnet-trace` put `ModuleDefinition.Write` on 30.34% of recorded stacks for [AutoMapper](profiles/AutoMapper.txt) and 37.02% for [MediatR](profiles/MediatR.txt) during 0.2.0 instrumentation. On AutoMapper, positioned reads (`PRead`) accounted for 6.74% of exclusive samples and collection shifts for 3.82%. These are single diagnostic captures of the old adapter. They describe the sampled stacks and cannot predict an end-to-end speedup.

Three changes address those costs.

- The Blood CLI launches a native build of the IL adapter. Each test job avoids starting a separate CoreCLR and JIT-compiling the adapter. The test command still runs on .NET.
- The adapter reads external portable PDBs into memory once, reuses the sequence-point lookup and appends the rewritten instruction stream in one pass. Incoming jumps and exception boundaries follow the new probe locations.
- A line and multiple branch destinations at **the same instruction** need one byte store. Each logical outcome keeps its own IL offsets, ordinal and hit state. When different sites contribute to one Coverlet key, only that key combines their hits. Direct edge mode still gives every path a private landing pad.

The trade-off is package size. The compressed Linux x64 CLI grew from 0.60 MB in [0.2.0](https://github.com/Hubert-Rybak/droplet/actions/runs/52715306215) to 2.73 MB in [0.3.0](https://github.com/Hubert-Rybak/droplet/actions/runs/52881711871), including the native runtime and its notices. The [clean-build fix](https://github.com/Hubert-Rybak/droplet/commit/a1e628a56a00ba114109c101695bb95605cb797f) ensures a separate restore downloads the runtime pack before publishing.

### Staging and instrumentation

| Project | Stores in 0.2.0 | Stores in 0.3.0 | 0.2.0 | 0.3.0 | Change | CPU before → after |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| GuardClauses | 684 | 604 | 531 ms | 76 ms | -85.7% | 515 → 82 ms |
| FluentValidation | 11,810 | 7,375 | 1,124 ms | 268 ms | -76.2% | 1,123 → 275 ms |
| MoreLINQ | 6,814 | 4,939 | 958 ms | 217 ms | -77.3% | 942 → 225 ms |
| AutoMapper | 6,460 | 5,315 | 1,073 ms | 284 ms | -73.5% | 1,074 → 290 ms |
| MediatR | 1,055 | 839 | 574 ms | 87 ms | -84.9% | 561 → 94 ms |

[The preparation benchmark](preparation.py) ran 24 pairs per suite, alternating which version went first. The clock starts immediately before launching the old `dotnet Droplet.IL.dll` process or discovering the new adapter’s reference framework with `dotnet --list-runtimes`. It stops after the adapter exits. Copying, reading symbols, rewriting IL and writing the staged DLL, PDB and probe files are included. Creating and deleting the temporary directory, the Blood front end, test execution and reporting are excluded. CPU time is child user plus system time reported by Linux. These timings are a separate experiment and should not be subtracted from the suite medians.

All 120 pairs had identical logical probe maps after removing storage metadata. Droplet 0.3.0 was quicker in every pair. In 0.2.0, a repeated branch key reused a byte but still emitted a store, so the store count is `points + aliases`. For example, AutoMapper had 6,448 logical points and 12 extra stores. The new implementation has one store per physical slot.

### Time inside the tests

Two individual tests illustrate why suite times vary. These durations are from one untimed audit per configuration, read from the VSTest `tests.trx` files. They are diagnostic observations. The wall-clock comparison above uses fresh runs without TRX logging.

| Test | Plain | 0.2.0 | 0.3.0 | Coverlet |
| --- | ---: | ---: | ---: | ---: |
| [AutoMapper · ConvertMapperThreading.Should_work](https://github.com/AutoMapper/AutoMapper/blob/f13753466880413af7e4b2f642240ee06514544a/src/UnitTests/Bug/ConvertMapperThreading.cs#L15-L24) | 3.02 s | 4.55 s | 2.43 s | 0.26 s |
| [MediatR · ShouldThrowExceptionWhenTimeoutOccurs](https://github.com/jbogard/MediatR/blob/fb309026775ef953a64fb5339d074426c1ad2c37/test/MediatR.Tests/GenericRequestHandlerTests.cs#L154-L176) | 15.91 s | 21.95 s | 13.76 s | 21.31 s |

AutoMapper’s test waits for five tasks that each create a mapping configuration. Several threading tests can overlap, so their durations cannot be added to recover elapsed time. The MediatR test [generates an assembly](https://github.com/jbogard/MediatR/blob/fb309026775ef953a64fb5339d074426c1ad2c37/test/MediatR.Tests/MicrosoftExtensionsDI/BaseGenericRequestHandlerTests.cs#L22-L23) and exercises generic registration until it times out. It took 15.91 seconds with plain VSTest in this audit. Both tests were included in every round.

## Which tests ran?

The manifest pins tags to complete commit IDs. All test assemblies target `net8.0`. AutoMapper's production DLL targets `net6.0` and runs under the .NET 8 test host.

| Checkout | Test assembly | Measured library | Passed | Skipped |
| --- | --- | --- | ---: | ---: |
| [GuardClauses v5.0](https://github.com/ardalis/GuardClauses/tree/ad43aa02babf3bc8aee8efc2258f5ad3571c8ec5) | `GuardClauses.UnitTests` | `Ardalis.GuardClauses` | 957 | 0 |
| [FluentValidation 11.11.0](https://github.com/FluentValidation/FluentValidation/tree/c8c6400fa2f467d65669b78804613d44066c1c33) | `FluentValidation.Tests` | `FluentValidation` | 927 | 1 |
| [MoreLINQ v4.2.0](https://github.com/morelinq/MoreLINQ/tree/9e8073d8b502fbc91697d3cdb25b97a23d71a6c4) | `MoreLinq.Test` | `MoreLinq` | 2,364 | 2 |
| [AutoMapper v13.0.1](https://github.com/AutoMapper/AutoMapper/tree/f13753466880413af7e4b2f642240ee06514544a) | `AutoMapper.UnitTests` | `AutoMapper` | 1,177 | 0 |
| [MediatR v12.4.1](https://github.com/jbogard/MediatR/tree/fb309026775ef953a64fb5339d074426c1ad2c37) | `MediatR.Tests` | `MediatR` | 155 | 2 |
| **Total per tool** | | | **5,580** | **5** |

We used Release builds and left the upstream C# sources, test cases and project files untouched. Three setup details matter for reproduction.

- **AutoMapper** ships a Linux API compatibility script without an executable bit. We made it executable and changed the path inside the downloaded 13.0.0 reference package from `lib/netstandard2.1/` to `lib/net6.0/`. The package only contains the latter. This affects the build-time API comparison.
- **MediatR** has registration tests that share static settings. A timeout assertion was unreliable with concurrent test collections. We set `parallelizeTestCollections` to `false` and `maxParallelThreads` to `1` in the build output's `xunit.runner.json` for all four configurations.
- **FluentValidation** maps its source paths to `/_/`. We passed `--exclude-assemblies-without-sources None` to Coverlet for every project so mapped paths did not result in an empty report. Both reports are compared with the checkout or deterministic prefix removed. Paths below the prefix are preserved.

## What matched?

Both versions of Droplet and Coverlet reported **10,611 of 12,190 lines covered** and **10,391 of 13,387 branch outcomes covered** in 345 files. Every covered and uncovered location agreed across the three coverage runs. These are binary line and branch results. Execution frequencies, class groupings, method coverage, complexity and XML formatting are outside this comparison.

Before timing each project, [the runner](run.py) performs one untimed run per configuration. It checks each version of Droplet against Coverlet independently.

1. VSTest writes a TRX file for each run. The harness compares the multiset of test names and outcomes, retaining duplicate counts. It replaces GUIDs and high-precision timestamps in display names because some theory arguments use `Guid.NewGuid()` and `DateTime.Now`. It checks VSTest’s passed and skipped totals separately.
2. [The comparator](parity.py) reads class-level Cobertura lines once, avoiding the duplicate method lists in Coverlet. It compares module names, the full set of file and line pairs, hit status, per-line branch fractions, overall counts and rates. A missing, extra or duplicated location fails the audit.
3. For each outcome it compares file, line, ordinal, original source and destination IL offsets, path index, hit status and whether it appears on the XML line. Coverlet's JSON and Droplet's `--branch-report` supply these details. The audit also checks the XML counts against the individual outcomes.

**Why JSON matters.** A generated method can contribute a branch to a line owned by a different method. Coverlet includes these outcomes in the report totals and JSON, but omits them from the line's `condition-coverage`. The audit checked all 57 such outcomes across FluentValidation (12), MoreLINQ (29) and AutoMapper (16). Droplet reports them with `listed: false`. Adding up the visible line annotations alone would miss them.

The published [audit](audit.json) records input DLL hashes and SHA-256 digests of the normalized, sorted line, branch, XML condition and test maps. The runner writes one digest per map after comparing the maps in memory. `summary.py --check` compares the coverage and test case digests, counts and revisions with this baseline. A different checkout path can change DLL bytes, so it leaves binary hashes out of that comparison.

## How the previous release reached parity

The first comparison exposed differences on every suite. The initial results use [the 0.1.0 code](https://github.com/Hubert-Rybak/droplet/tree/892f14c) with strong-name staging enabled so all five libraries could run. The unmodified 0.1.0 CLI rejected strong-named assemblies. The corrected columns give the identical counts from Droplet 0.2.0, Droplet 0.3.0 and Coverlet 6.0.4.

| Suite | Initial lines | Corrected lines | Initial branches | Corrected branches |
| --- | ---: | ---: | ---: | ---: |
| GuardClauses | 167/408 | 167/408 (40.93%) | 212/246 | 230/246 (93.49%) |
| FluentValidation | 3,864/4,062 | 3,812/4,062 (93.84%) | 5,374/7,833 | 5,504/7,705 (71.43%) |
| MoreLINQ | 2,493/3,288 | 2,472/3,286 (75.22%) | 2,185/2,813 | 2,334/2,838 (82.24%) |
| AutoMapper | 3,608/3,811 | 3,600/3,811 (94.46%) | 2,228/2,566 | 2,049/2,234 (91.71%) |
| MediatR | 569/623 | 560/623 (89.88%) | 369/514 | 274/364 (75.27%) |

- **Overlapping sequence points.** A hit on an outer expression used to make unexecuted nested statements appear covered. The Blood aggregator now gives strictly nested spans precedence.
- **Shared destinations.** Several conditional jumps can reach the same instruction. This accounted for the 18 additional hits in GuardClauses. Droplet now credits shared destinations by default. Choose `--branch-mode edge` to inspect direct control flow instead.
- **Generated code.** The adapter now accounts for compiler-generated async and iterator dispatch, disposal paths, delegate caches, exception filters and display classes. It maps branches to their original IL offsets before rewriting the method.
- **Strong names.** Droplet can stage a strong-named IL library for CoreCLR. It retains the public key for assembly identity and clears the signature flag on the disposable copy.

The [CI regression test](../../tests/compare.py) runs the same comparator on a small [fixture](../../tests/Decisions/Prices.cs) in Debug and Release. The five larger upstream projects are an opt-in benchmark.

## What the timer includes

We measured on a shared Debian 13 x64 worker with an AMD EPYC 9V74, a four-CPU quota and 16 GiB of RAM. Both local builds used Blood 0.0.28 with a generic CPU target, .NET SDK 8.0.428, runtime 8.0.34 and VSTest 17.11.2. Coverlet identified itself as `6.0.4.1+90b21079d4`.

We also rebuilt the Blood executables with 0.0.27 using the same sources, linker and CPU target. For each Droplet version the two compilers produced identical CLI bytes. The .NET adapters are separate builds. These benchmarks compare the two Droplet versions under the same compiler and do not measure a compiler speedup.

After the audit, each suite ran 24 rounds of four fresh processes, one at a time. Every permutation of the four configurations ran once. Each block of four rounds placed every configuration in every position once. That gives **480 timed invocations**, with no outliers removed. Both versions of Droplet and Coverlet wrote a single Cobertura file to a fresh directory. The timed commands omitted TRX and detailed JSON output. We used Coverlet’s `--single-hit` option to measure binary coverage.

The timer starts just before process launch and stops after exit. It includes startup, staging where applicable, instrumentation, the tests, reporting and cleanup. It excludes restore, compilation, log parsing and verification. We report the median elapsed time without subtracting the plain run.

The harness rejects any nonzero exit, missing test summary, change in passed or skipped counts, or change to a checked input DLL, PDB or JSON file. It checks every timed XML report against the audited Coverlet reference for binary line hits, per-line branch counts, totals and rates. Only the untimed audit compares individual IL paths.

As a separate check, we compared all 360 timed coverage reports with an earlier set of Coverlet reports from the same five revisions using its default hit counting. Reducing each hit count to covered or missed gave identical source-line results, per-line conditions and totals. The detailed JSON audits also matched all 13,387 branch identities and hit states from those earlier runs.

## Reproduce

Use a disposable Linux workspace with Git, Bash, curl, unzip, Python 3.10+, the [.NET and Blood build prerequisites](../../README.md#build-from-source) and access to GitHub and NuGet. The runner builds and executes third-party code. Coverlet instruments its inputs in place. Use a runner without secrets.

Run these commands from a full clone of Droplet. The previous release had no compiler pin. The commands below set it in the temporary copy so both versions build with Blood 0.0.28.

```bash
work=$(mktemp -d)
mkdir "$work/previous"
git archive 27f178b21a21b6dfdebe7246d283abf36f44e1f8 | tar -x -C "$work/previous"
(cd "$work/previous" && blood toolchain use 0.0.28)
"$work/previous/build.sh"
previous="$work/previous/dist/droplet"
./build.sh
dotnet tool install --tool-path "$work/tools" coverlet.console --version 6.0.4
export PATH="$work/tools:$PATH"
python3 benchmarks/real/run.py --work "$work/checkouts" --out "$work/results" \
  --rounds 24 --baseline "$previous" --only AutoMapper --only MediatR \
  --only GuardClauses --only FluentValidation --only MoreLINQ
python3 benchmarks/real/summary.py "$work/results" --check
python3 benchmarks/real/summary.py "$work/results" --spread
python3 benchmarks/real/preparation.py --work "$work/checkouts" \
  --baseline "$previous" --out "$work/preparation.csv" --rounds 24
```

For coverage alone, use `--rounds 0`. Omit `--baseline` to compare just plain VSTest, the current CLI and Coverlet. Each `--only` selects a suite. With no `--only`, the runner uses every entry in the manifest. Use a new `--out` directory each time. Pass `--reuse` to run again against the same disposable builds. The runner prints the location of all process logs, TRX files and coverage reports.

### Capture a profile

For an individual job, use [`--timings`](../../README.md#custom-runners). To inspect the previous adapter with the same CPU sampler, continue from the reproduction steps. Use a fresh output directory for each capture.

```bash
dotnet tool install --tool-path "$work/tools" dotnet-trace --version 8.0.547301
for project in AutoMapper MediatR; do
  case "$project" in
    AutoMapper) suite=src/UnitTests/bin/Release/net8.0/AutoMapper.UnitTests.dll ;;
    MediatR) suite=test/MediatR.Tests/bin/Release/net8.0/MediatR.Tests.dll ;;
  esac
  trace="$work/$project.nettrace"
  stage=$(mktemp -d)
  dotnet-trace collect --profile cpu-sampling --output "$trace" -- \
    dotnet "$work/previous/dist/Droplet.IL.dll" "$stage" \
      "$work/checkouts/$project/$suite" coverlet "$project.dll"
  dotnet-trace report "$trace" topN -n 12 --inclusive
  dotnet-trace report "$trace" topN -n 12
done
```

### Regenerate the tables and chart

These commands read the committed data without building or running any .NET projects.

```bash
python3 benchmarks/real/summary.py
python3 benchmarks/real/summary.py --compact
python3 benchmarks/real/summary.py --spread
python3 benchmarks/real/preparation.py
python3 benchmarks/real/chart.py > benchmarks/real/timings.svg
```

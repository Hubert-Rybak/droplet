# Droplet and Coverlet on five .NET suites

[Timings](results.csv) · [Coverage audit](audit.json) · [Revisions](projects.json) · [Runner](run.py) · [Report comparator](parity.py)

We ran the same prebuilt test DLLs with plain VSTest, [Droplet 0.2.0](https://github.com/Hubert-Rybak/droplet/tree/42f24e2de24d108cc7e9ac04ac74a595d4124773) and [Coverlet Console 6.0.4](https://www.nuget.org/packages/coverlet.console/6.0.4). Each row measures one production library and the full test assembly listed below. No test cases, source files or generated code were filtered out by the harness.

## Results

| Project | Passed | Lines | Branches | Plain | Droplet | Coverlet | Time vs Coverlet |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| [GuardClauses](https://github.com/ardalis/GuardClauses/tree/ad43aa02babf3bc8aee8efc2258f5ad3571c8ec5) | 957 | 167/408 | 230/246 | 3.98 s | 4.21 s | 5.01 s | -15.8% |
| [FluentValidation](https://github.com/FluentValidation/FluentValidation/tree/c8c6400fa2f467d65669b78804613d44066c1c33) | 927 | 3,812/4,062 | 5,504/7,705 | 10.47 s | 12.34 s | 13.87 s | -11.0% |
| [MoreLINQ](https://github.com/morelinq/MoreLINQ/tree/9e8073d8b502fbc91697d3cdb25b97a23d71a6c4) | 2,364 | 2,472/3,286 | 2,334/2,838 | 9.55 s | 11.02 s | 14.63 s | -24.7% |
| [AutoMapper](https://github.com/AutoMapper/AutoMapper/tree/f13753466880413af7e4b2f642240ee06514544a) | 1,177 | 3,600/3,811 | 2,049/2,234 | 8.99 s | 11.70 s | 12.32 s | -5.0% |
| [MediatR](https://github.com/jbogard/MediatR/tree/fb309026775ef953a64fb5339d074426c1ad2c37) | 155 | 560/623 | 274/364 | 28.06 s | 28.50 s | 28.83 s | -1.1% |

The last column is the percentage change in median wall time, calculated as `100 × (Droplet / Coverlet − 1)`. Negative means less time with Droplet. Fractions show covered / total for both collectors. A covered line contributes one even if the tests hit it many times.

### Variation between runs

![Individual elapsed times in seconds, with a median marker for each tool on each suite](timings.svg)

| Project | Plain IQR | Droplet IQR | Coverlet IQR | Paired change | Droplet quicker |
| --- | ---: | ---: | ---: | ---: | ---: |
| [GuardClauses](https://github.com/ardalis/GuardClauses/tree/ad43aa02babf3bc8aee8efc2258f5ad3571c8ec5) | 3.51–4.31 s | 3.90–4.56 s | 4.63–5.69 s | -20.0% | 9/12 |
| [FluentValidation](https://github.com/FluentValidation/FluentValidation/tree/c8c6400fa2f467d65669b78804613d44066c1c33) | 9.56–11.26 s | 11.16–12.82 s | 12.56–14.41 s | -12.2% | 9/12 |
| [MoreLINQ](https://github.com/morelinq/MoreLINQ/tree/9e8073d8b502fbc91697d3cdb25b97a23d71a6c4) | 8.92–10.94 s | 9.78–11.89 s | 14.19–15.18 s | -24.2% | 11/12 |
| [AutoMapper](https://github.com/AutoMapper/AutoMapper/tree/f13753466880413af7e4b2f642240ee06514544a) | 8.22–10.36 s | 10.35–12.71 s | 9.61–14.87 s | +2.0% | 4/12 |
| [MediatR](https://github.com/jbogard/MediatR/tree/fb309026775ef953a64fb5339d074426c1ad2c37) | 25.29–29.91 s | 27.76–29.64 s | 28.29–30.65 s | -0.1% | 6/12 |

The interquartile range (IQR) spans the middle 50% of samples, with inclusive linear interpolation. Paired change is the median of the 12 individual round changes, each computed as `100 × (Droplet / Coverlet − 1)`. The last column counts rounds where Droplet finished sooner. Timings on a shared worker can move substantially, including between consecutive runs. Compare within a row and time your own CI job before changing a budget.

**Why the two measures can disagree.** On AutoMapper the ratio of medians favored Droplet by 5.0%, yet Droplet was quicker in only four rounds. Its median paired time was 2.0% higher. Coverlet's times ranged from 7.75 to 26.74 seconds. We kept both extremes. These results give no clear winner for that suite. On MediatR each tool won six rounds and the median paired change was just −0.1%.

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
- **MediatR** has registration tests that share static settings. A timeout assertion was unreliable with concurrent test collections. We set `parallelizeTestCollections` to `false` and `maxParallelThreads` to `1` in the build output's `xunit.runner.json` for all three runners.
- **FluentValidation** maps its source paths to `/_/`. We passed `--exclude-assemblies-without-sources None` to Coverlet for every project so mapped paths did not result in an empty report. Both reports are compared with the checkout or deterministic prefix removed. Paths below the prefix are preserved.

## What matched?

Both tools reported **10,611 of 12,190 lines covered** and **10,391 of 13,387 branch outcomes covered** in 345 files. Every covered and uncovered location agreed between the collectors. These are binary line and branch results. Execution frequencies, class groupings, method coverage, complexity and XML formatting are outside this comparison.

Before timing each project, [the runner](run.py) performs one untimed run per tool.

1. VSTest writes a TRX file for each run. The harness compares the multiset of test names and outcomes, retaining duplicate counts. It replaces GUIDs and high-precision timestamps in display names because some theory arguments use `Guid.NewGuid()` and `DateTime.Now`. It checks VSTest’s passed and skipped totals separately.
2. [The comparator](parity.py) reads class-level Cobertura lines once, avoiding the duplicate method lists in Coverlet. It compares module names, the full set of file and line pairs, hit status, per-line branch fractions, overall counts and rates. A missing, extra or duplicated location fails the audit.
3. For each outcome it compares file, line, ordinal, original source and destination IL offsets, path index, hit status and whether it appears on the XML line. Coverlet's JSON and Droplet's `--branch-report` supply these details. The audit also checks the XML counts against the individual outcomes.

**Why JSON matters.** A generated method can contribute a branch to a line owned by a different method. Coverlet includes these outcomes in the report totals and JSON, but omits them from the line's `condition-coverage`. The audit checked all 57 such outcomes across FluentValidation (12), MoreLINQ (29) and AutoMapper (16). Droplet reports them with `listed: false`. Adding up the visible line annotations alone would miss them.

The published [audit](audit.json) records input DLL hashes and SHA-256 digests of the normalized, sorted line, branch, XML condition and test maps. The runner writes one digest per map after comparing both maps in memory. `summary.py --check` compares the coverage digests, counts and revisions with this baseline. A different checkout path can change DLL bytes, so it leaves binary hashes out of that comparison.

## What changed in Droplet?

The first comparison exposed differences on every suite. The initial results use [the 0.1.0 code](https://github.com/Hubert-Rybak/droplet/tree/892f14c) with strong-name staging enabled so all five libraries could run. The unmodified 0.1.0 CLI rejected strong-named assemblies. The corrected columns give the identical counts from Droplet 0.2.0 and Coverlet 6.0.4.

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

We measured on a shared Debian 13 x64 worker with an AMD EPYC 9V74, a four-CPU quota and 16 GiB of RAM. The build used Blood 0.0.27 with a generic CPU target, .NET SDK 8.0.428, .NET runtime 8.0.34 and VSTest 17.11.2. Coverlet identified itself as `6.0.4.1+90b21079d4`.

After the audit, each suite ran 12 rounds of three fresh processes. Every permutation of the three tools ran twice, for 180 timed invocations. Processes ran one at a time. No samples were trimmed. Both collectors wrote a single Cobertura file to a fresh directory, with no TRX or JSON work inside the timer. We used Coverlet’s `--single-hit` option to measure binary coverage.

The timer starts just before process launch and stops after exit. It includes startup, staging where applicable, instrumentation, the tests, reporting and cleanup. It excludes restore, compilation, log parsing and verification. We report the median elapsed time without subtracting the plain run.

The harness rejects any nonzero exit, missing test summary, change in passed or skipped counts, or change to a checked input DLL, PDB or JSON file. It checks every timed XML report against the audited Coverlet reference for binary line hits, per-line branch counts, totals and rates. Only the untimed audit compares individual IL paths.

As a separate cross-check, we compared all 120 timed coverage reports with an earlier set of Coverlet runs using its default hit counting. After reducing hits to covered or missed, all source-line results, per-line conditions and totals agreed. All 13,387 branch identities and hit states also matched the earlier JSON reports.

## Reproduce

Use a disposable Linux workspace with Git, Bash, curl, unzip, Python 3.10+, the [.NET and Blood build prerequisites](../../README.md#build-from-source) and access to GitHub and NuGet. The runner builds and executes third-party code. Coverlet instruments its inputs in place. Use a runner without secrets.

From the Droplet repository root, run the following.

```bash
./build.sh
work=$(mktemp -d)
dotnet tool install --tool-path "$work/tools" coverlet.console --version 6.0.4
export PATH="$work/tools:$PATH"
python3 benchmarks/real/run.py --work "$work/checkouts" --out "$work/results" --rounds 12
python3 benchmarks/real/summary.py "$work/results" --check
python3 benchmarks/real/summary.py "$work/results" --spread
```

For coverage alone, use `--rounds 0`. Repeat `--only` to select suites, for example `--only GuardClauses --only MoreLINQ`. Use a new `--out` directory each time. Pass `--reuse` to run again against the same disposable builds. The runner prints the location of all process logs, TRX files and coverage reports.

To recompute the published tables without running any tests, use `python3 benchmarks/real/summary.py` and `python3 benchmarks/real/summary.py --spread`. Regenerate the plot with `python3 benchmarks/real/chart.py > benchmarks/real/timings.svg`.

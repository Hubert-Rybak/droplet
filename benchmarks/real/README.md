# Coverage and elapsed time on five .NET projects

Each comparison runs the same prebuilt test DLL three ways. Plain VSTest establishes the test results. Droplet and Coverlet Console each collect one product assembly. A timing only enters the CSV if the tests pass and the coverage matches the reference.

- [Coverage across releases](#coverage-across-releases)
- [How the runs work](#how-the-runs-work)
- [Reproduce a comparison](#reproduce-a-comparison)
- [Native preparation profile](#native-preparation-profile)
- [Small workloads](../README.md)

## .NET 10

**Coverlet Console 10.1.1** · SDK 10.0.405 · runtime 10.0.16 · VSTest 18.7.1

| Project | Passed | Lines | Branches | Plain | Droplet | Coverlet | vs Coverlet |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| [GuardClauses](https://github.com/ardalis/GuardClauses/tree/ad43aa02babf3bc8aee8efc2258f5ad3571c8ec5) | 957 | 167/408 | 214/246 | 3.87 s | 3.86 s | 5.48 s | -29.6% |
| [FluentValidation](https://github.com/FluentValidation/FluentValidation/tree/c8c6400fa2f467d65669b78804613d44066c1c33) | 927 | 3,812/4,062 | 3,779/4,547 | 9.82 s | 10.15 s | 13.13 s | -22.8% |
| [MoreLINQ](https://github.com/morelinq/MoreLINQ/tree/d217ab1e8eac68247650c27e977b767dd66bcab0) | 2,385 | 2,511/3,348 | 2,025/2,445 | 7.54 s | 7.38 s | 10.76 s | -31.4% |
| [AutoMapper](https://github.com/AutoMapper/AutoMapper/tree/f13753466880413af7e4b2f642240ee06514544a) | 1,177 | 3,600/3,811 | 1,984/2,204 | 7.84 s | 8.75 s | 9.48 s | -7.8% |
| [MediatR](https://github.com/jbogard/MediatR/tree/fb309026775ef953a64fb5339d074426c1ad2c37) | 155 | 560/623 | 242/328 | 23.30 s | 23.62 s | 24.99 s | -5.5% |

![Individual .NET 10 runs and medians for plain VSTest, Droplet and Coverlet](timings.svg)

[Raw timings](results.csv) · [Coverage and test digests](audit.json)

Droplet finished sooner than Coverlet in **15 of 24 rounds on AutoMapper** and **19 of 24 on MediatR**. Median wall time fell by 7.8% and 5.5%, respectively. Most of the time went to the test command. On MediatR the median command took 23.52 seconds, while preparation took 73.5 ms and writing the report took 1 ms.

<details>
<summary>Spread, paired differences and Droplet phase timings</summary>

| Project | Plain IQR | Droplet IQR | Coverlet IQR | Paired vs Coverlet |
| --- | ---: | ---: | ---: | ---: |
| [GuardClauses](https://github.com/ardalis/GuardClauses/tree/ad43aa02babf3bc8aee8efc2258f5ad3571c8ec5) | 3.41–4.26 s | 3.61–4.77 s | 4.79–5.87 s | -22.5% (20/24) |
| [FluentValidation](https://github.com/FluentValidation/FluentValidation/tree/c8c6400fa2f467d65669b78804613d44066c1c33) | 9.26–10.29 s | 10.05–10.89 s | 12.22–13.64 s | -19.8% (24/24) |
| [MoreLINQ](https://github.com/morelinq/MoreLINQ/tree/d217ab1e8eac68247650c27e977b767dd66bcab0) | 6.88–7.80 s | 7.16–8.40 s | 10.04–11.19 s | -26.4% (22/24) |
| [AutoMapper](https://github.com/AutoMapper/AutoMapper/tree/f13753466880413af7e4b2f642240ee06514544a) | 7.23–8.39 s | 7.43–9.76 s | 8.99–10.04 s | -14.0% (15/24) |
| [MediatR](https://github.com/jbogard/MediatR/tree/fb309026775ef953a64fb5339d074426c1ad2c37) | 22.33–24.78 s | 22.99–24.53 s | 24.73–26.50 s | -8.2% (19/24) |

| Project | Prepare | Command | Report |
| --- | ---: | ---: | ---: |
| [GuardClauses](https://github.com/ardalis/GuardClauses/tree/ad43aa02babf3bc8aee8efc2258f5ad3571c8ec5) | 83.0 ms | 3,767.5 ms | 2.0 ms |
| [FluentValidation](https://github.com/FluentValidation/FluentValidation/tree/c8c6400fa2f467d65669b78804613d44066c1c33) | 190.5 ms | 9,931.5 ms | 9.0 ms |
| [MoreLINQ](https://github.com/morelinq/MoreLINQ/tree/d217ab1e8eac68247650c27e977b767dd66bcab0) | 184.0 ms | 7,173.5 ms | 5.0 ms |
| [AutoMapper](https://github.com/AutoMapper/AutoMapper/tree/f13753466880413af7e4b2f642240ee06514544a) | 142.0 ms | 8,568.0 ms | 5.0 ms |
| [MediatR](https://github.com/jbogard/MediatR/tree/fb309026775ef953a64fb5339d074426c1ad2c37) | 73.5 ms | 23,524.0 ms | 1.0 ms |

</details>

## .NET 8

**Coverlet Console 6.0.4** · SDK 8.0.428 · runtime 8.0.34 · VSTest 17.11.2

| Project | Passed | Lines | Branches | Plain | Droplet | Coverlet | vs Coverlet |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| [GuardClauses](https://github.com/ardalis/GuardClauses/tree/ad43aa02babf3bc8aee8efc2258f5ad3571c8ec5) | 957 | 167/408 | 230/246 | 3.33 s | 3.43 s | 4.22 s | -18.7% |
| [FluentValidation](https://github.com/FluentValidation/FluentValidation/tree/c8c6400fa2f467d65669b78804613d44066c1c33) | 927 | 3,812/4,062 | 5,504/7,705 | 8.78 s | 9.24 s | 11.74 s | -21.3% |
| [MoreLINQ](https://github.com/morelinq/MoreLINQ/tree/9e8073d8b502fbc91697d3cdb25b97a23d71a6c4) | 2,364 | 2,472/3,286 | 2,334/2,838 | 6.95 s | 7.09 s | 9.74 s | -27.2% |
| [AutoMapper](https://github.com/AutoMapper/AutoMapper/tree/f13753466880413af7e4b2f642240ee06514544a) | 1,177 | 3,600/3,811 | 2,049/2,234 | 8.10 s | 7.47 s | 9.89 s | -24.4% |
| [MediatR](https://github.com/jbogard/MediatR/tree/fb309026775ef953a64fb5339d074426c1ad2c37) | 155 | 560/623 | 274/364 | 22.20 s | 22.37 s | 23.85 s | -6.2% |

[Every run and median](net8/timings.svg) · [Raw timings](net8/results.csv) · [Coverage and test digests](net8/audit.json)

Droplet finished sooner in **22 of 24 rounds on AutoMapper** and **18 of 24 on MediatR**. The median reductions were 24.4% and 6.2%, respectively.

<details>
<summary>Spread, paired differences and Droplet phase timings</summary>

| Project | Plain IQR | Droplet IQR | Coverlet IQR | Paired vs Coverlet |
| --- | ---: | ---: | ---: | ---: |
| [GuardClauses](https://github.com/ardalis/GuardClauses/tree/ad43aa02babf3bc8aee8efc2258f5ad3571c8ec5) | 2.94–3.76 s | 3.23–3.70 s | 3.80–4.50 s | -17.2% (20/24) |
| [FluentValidation](https://github.com/FluentValidation/FluentValidation/tree/c8c6400fa2f467d65669b78804613d44066c1c33) | 8.09–9.38 s | 8.46–9.68 s | 10.99–12.62 s | -23.1% (24/24) |
| [MoreLINQ](https://github.com/morelinq/MoreLINQ/tree/9e8073d8b502fbc91697d3cdb25b97a23d71a6c4) | 6.28–7.43 s | 6.73–7.51 s | 9.33–10.92 s | -28.7% (23/24) |
| [AutoMapper](https://github.com/AutoMapper/AutoMapper/tree/f13753466880413af7e4b2f642240ee06514544a) | 6.59–8.57 s | 6.79–8.11 s | 8.67–10.66 s | -19.5% (22/24) |
| [MediatR](https://github.com/jbogard/MediatR/tree/fb309026775ef953a64fb5339d074426c1ad2c37) | 21.05–22.84 s | 21.15–23.36 s | 22.02–25.16 s | -8.3% (18/24) |

| Project | Prepare | Command | Report |
| --- | ---: | ---: | ---: |
| [GuardClauses](https://github.com/ardalis/GuardClauses/tree/ad43aa02babf3bc8aee8efc2258f5ad3571c8ec5) | 66.5 ms | 3,322.0 ms | 1.0 ms |
| [FluentValidation](https://github.com/FluentValidation/FluentValidation/tree/c8c6400fa2f467d65669b78804613d44066c1c33) | 135.5 ms | 9,062.5 ms | 5.5 ms |
| [MoreLINQ](https://github.com/morelinq/MoreLINQ/tree/9e8073d8b502fbc91697d3cdb25b97a23d71a6c4) | 151.5 ms | 6,896.5 ms | 5.0 ms |
| [AutoMapper](https://github.com/AutoMapper/AutoMapper/tree/f13753466880413af7e4b2f642240ee06514544a) | 153.0 ms | 7,319.5 ms | 5.5 ms |
| [MediatR](https://github.com/jbogard/MediatR/tree/fb309026775ef953a64fb5339d074426c1ad2c37) | 73.0 ms | 22,281.5 ms | 2.0 ms |

</details>

## Coverage across releases

Each link opens an audit with the Git revisions, binary digests, test results and coverage digests for all five projects. Within a target framework the same DLLs and test cases were used across all rows. The counts are sums over the five product assemblies. Every row matched its stated reference.

| Target | Coverlet | Passed / skipped | Lines | Branches |
| --- | --- | ---: | ---: | ---: |
| net10.0 | [10.1.1](audit.json) | 5,601 / 5 | 10,650/12,252 | 8,244/9,770 |
| net10.0 | [10.1.0](compatibility/net10-coverlet10.1.0.json) | 5,601 / 5 | 10,650/12,252 | 8,244/9,770 |
| net10.0 | [10.0.1](compatibility/net10-coverlet10.0.1.json) | 5,601 / 5 | 10,650/12,252 | 10,131/13,136 |
| net10.0 | [10.0.0](compatibility/net10-coverlet10.0.0.json) | 5,601 / 5 | 10,650/12,252 | 10,228/13,136 |
| net8.0 | [10.1.1](compatibility/net8-coverlet10.1.1.json) | 5,580 / 5 | 10,611/12,190 | 8,403/10,005 |
| net8.0 | [10.1.0](compatibility/net8-coverlet10.1.0.json) | 5,580 / 5 | 10,611/12,190 | 8,403/10,005 |
| net8.0 | [10.0.1](compatibility/net8-coverlet10.0.1.json) | 5,580 / 5 | 10,611/12,190 | 10,290/13,371 |
| net8.0 | [10.0.0](compatibility/net8-coverlet10.0.0.json) | 5,580 / 5 | 10,611/12,190 | 10,387/13,371 |
| net8.0 | [6.0.4](net8/audit.json) | 5,580 / 5 | 10,611/12,190 | 10,391/13,387 |

A change in branch totals between rows can come from the reference itself. Coverlet 10.0.1 separates some taken jumps from fall-through. Version 10.1.0 skips additional compiler-generated decisions such as cached delegates on generic types. Version 10.1.1 excludes unreachable outcomes from coverage totals and keeps local functions when excluding `CompilerGenerated`. The [targeted tests](../../tests/net10/verify.py) exercise differences that the upstream suites do not trigger, including an unreachable decision, a jump before a try block and XPlat attribute filters.

### What the audit verifies

1. **Test identity.** The untimed pass compares the multiset of TRX test names and results. Names containing generated GUIDs and fractional ISO timestamps are normalized. Failed tests, missing results or changed pass and skip counts stop the run.
2. **Every line.** The [comparator](parity.py) checks the selected package, line and branch totals, rates, file paths, line numbers and hit states. It compares all class-level Cobertura condition counts and percentages. Method-level lines in Coverlet XML would duplicate the class-level entries.
3. **Every branch.** Coverlet JSON and Droplet branch JSON must agree on each document, source line, ordinal, original IL offset, destination offset, path and hit. The audit checks reachability and whether the branch belongs in the XML line list. Outcomes without a corresponding XML condition still count in the audit.
4. **Build integrity.** The harness hashes adjacent DLLs, PDBs and JSON files before the first run and after every command. Coverlet instruments in place. Droplet stages a copy. Both must leave the same original files behind.

This tests hit or miss. Droplet reports classes by source document and does not produce method coverage or execution frequencies. The digests describe the normalized data. Timestamps, XML layout and local checkout paths can differ.

## How the runs work

24 timed rounds followed one untimed audit per suite and reference. Each timed round includes three fresh processes, one at a time. Every block of six uses all six orders. A timed run writes Cobertura only and checks the test counts, every line hit, every condition count and report totals against the audit. No TRX logging or branch JSON is timed.

- The main tables show median elapsed seconds. Negative changes mean Droplet finished sooner. The percentage is `100 × (median(Droplet) / median(Coverlet) − 1)`.
- The detail tables show the 25th to 75th percentiles. The paired column gives the median percentage change computed **within each round** and the number of rounds Droplet finished sooner.
- `--timings` measures staging and instrumentation, the child command, and report generation. The parent measures the entire CLI, including process startup and cleanup. The individual phase medians need not sum to the wall-time median.
- The host was a shared Linux x64 machine with an AMD EPYC 9V74, a four-CPU quota and 16 GiB of memory. Runs used Droplet 0.4.0 built with Blood 0.0.29. Scheduling and test duration vary. Small differences can change sign on another runner.

On a few suites, the Droplet median fell slightly below plain VSTest. The timings overlap. Treat those differences as run-to-run variation when estimating the cost of coverage.

The [compiler pin](../../package.blood) moved to Blood 0.0.30 after timing. On the benchmark host it produced a byte-identical `droplet` executable. The native .NET helper also had identical machine code. Its build identifiers and debug checksum changed.

### Builds and runner settings

The [manifest](projects.json) pins every revision. Builds use Release mode. The .NET 10 build sets both target framework properties to `net10.0`, disables analyzers and allows warnings in these upstream projects. No product or test source is patched.

- **MoreLINQ** uses v4.2.0 on .NET 8. Simply retargeting the tag to .NET 10 fails to compile. The new LINQ `Index` method returns a tuple where that code expects a key-value pair. The .NET 10 run pins [an upstream revision with native .NET 10 support](https://github.com/morelinq/MoreLINQ/tree/d217ab1e8eac68247650c27e977b767dd66bcab0).
- **AutoMapper** needs its Linux API compatibility prebuild script made executable and pointed at the baseline package’s `lib/net6.0` folder.
- **MediatR** runs xUnit collections serially because registration tests change shared static configuration.
- All three commands receive a 5,000 ms VSTest shutdown grace period by default, so a busy runner can finish writing Coverlet counters. It is an upper bound on the wait. The harness sets `VSTEST_TESTHOST_SHUTDOWN_TIMEOUT` only if unset.
- Coverlet uses `--single-hit`, an assembly filter and `--exclude-assemblies-without-sources None`. Some portable PDBs use the virtual path `/_/`. Both tools include those documents. The audit normalizes the checkout root and `/_/` before comparing source paths.

## Reproduce a comparison

Start with the [source build](../../README.md#build-from-source). Install Python 3.10+, Git and the SDK for the test target. Use an empty disposable directory for each target. The script downloads, builds and executes pinned third-party projects.

```bash
work=$(mktemp -d)
dotnet tool install --tool-path "$work/ref" coverlet.console --version 10.1.1 --framework net10.0
PATH="$work/ref:$PATH" python3 benchmarks/real/run.py \
  --work "$work/net10" --out "$work/current" --framework net10.0 --rounds 24
python3 benchmarks/real/summary.py "$work/current" --check
```

Use `--rounds 0` to audit without timing. Append `--only AutoMapper --only MediatR` for a subset. For another Coverlet version, install the reference in a separate tool directory and reuse the pinned binaries. The harness detects the Console version and selects the corresponding Droplet rules.

```bash
dotnet tool install --tool-path "$work/other" coverlet.console --version 10.1.0 --framework net10.0
PATH="$work/other:$PATH" python3 benchmarks/real/run.py \
  --work "$work/net10" --reuse --out "$work/compare" --framework net10.0 --rounds 0
python3 benchmarks/real/summary.py "$work/compare" --check
```

The .NET 8 comparison needs SDK 8.0.428 alongside the SDK used to build Droplet.

```bash
dotnet tool install --tool-path "$work/legacy" coverlet.console --version 6.0.4 --framework net8.0
PATH="$work/legacy:$PATH" python3 benchmarks/real/run.py \
  --work "$work/net8" --out "$work/legacy-results" --framework net8.0 --rounds 24
python3 benchmarks/real/summary.py "$work/legacy-results" --check
```

To check a Coverlet 10 release against these .NET 8 assemblies, choose the .NET 8 build of the reference tool. For example, the .NET 10 build of Console 10.0.1 can inject a `System.Runtime` 10 reference into an assembly that must load on .NET 8. Droplet uses the same binary for both targets.

```bash
dotnet tool install --tool-path "$work/ref8" coverlet.console --version 10.0.1 --framework net8.0
PATH="$work/ref8:$PATH" python3 benchmarks/real/run.py \
  --work "$work/net8" --reuse --out "$work/compare8" --framework net8.0 --rounds 0
python3 benchmarks/real/summary.py "$work/compare8" --check
```

Builds at another path may produce different binary hashes. The local audit checks input stability within the run. The `--check` option compares the upstream revision, normalized test identities and coverage data with the published results. Each output directory must be new.

## Native preparation profile

These are CPU samples taken from the same native helper used in the benchmarks. Each row combines 24 preparations of the prebuilt .NET 10 project. No test host ran during these captures.

| Project | Samples | Copy files | Plan methods | Find branches | Rewrite IL | Write module | Write map |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| AutoMapper | 1,766 | 22.0% | 15.3% | 3.3% | 12.6% | 31.4% | 1.7% |
| MediatR | 1,582 | 49.8% | 9.4% | 3.0% | 3.4% | 16.2% | 0.5% |

[Sample counts by run](profile.csv) · [Profiler and aggregation](profile.py)

For **AutoMapper**, the largest measured share was writing the instrumented assembly (31.4%). For **MediatR**, copying files accounted for 49.8% of samples. These operations happen during preparation, before the test command runs.

Each percentage is the fraction of samples whose stack includes that operation. Finding branches is part of planning methods. Operations can overlap, some samples come from runtime code, and the percentages do not sum to 100. The table describes CPU activity. For elapsed preparation time, use the phase tables above.

Droplet reads the selected DLLs and symbols into memory, writes the instrumented copies directly into a temporary directory, and copies unrelated files concurrently on multicore hosts with larger build directories. Cecil can keep a large graph of metadata live until writing finishes. On hosts with enough memory, the helper requests a bounded no-GC region for larger inputs. Normal collection resumes if the budget runs out. The helper exits before VSTest starts.

### Reproduce the profile

Use the same source build and .NET 10 checkout directory as above. Install GNU Binutils and the gperftools CPU profiler (`libprofiler.so.0`). Keep the native debug symbols alongside `Droplet.IL` in the local publish folder.

```bash
python3 benchmarks/real/profile.py --work "$work/net10" --out "$work/profile.csv" --runs 24
```

The script verifies the local publish output against `dist/droplet-il`, samples each process at a requested 1,000 Hz, resolves each process’s load addresses with the matching debug symbols and checks that the original binaries stay unchanged. Profiling is separate from all wall-time runs.

### Regenerate the tables and charts

These commands read the committed data and do not run any third-party code.

```bash
python3 benchmarks/real/summary.py --matrix
python3 benchmarks/real/summary.py --compact
for dir in benchmarks/real benchmarks/real/net8; do
  python3 benchmarks/real/summary.py "$dir" --check
  python3 benchmarks/real/summary.py "$dir" --spread
  python3 benchmarks/real/summary.py "$dir" --phases
  python3 benchmarks/real/chart.py "$dir/results.csv" > "$dir/timings.svg"
done
```

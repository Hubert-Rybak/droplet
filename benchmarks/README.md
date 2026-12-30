# Timing the complete CLI

See [five open-source .NET suites](real) for the Droplet 0.2.0 comparison, per-line and per-branch checks, and reproduction commands.

## Original Droplet 0.1.0 benchmarks

[Raw samples](results.csv) · [Harness](run.py) · [Summary](summary.py)

These are elapsed times on a shared Linux x64 worker with an AMD EPYC 9V74, a four-CPU quota and 16 GiB of RAM. The build used Blood 0.0.27 with a generic CPU target, .NET SDK 8.0.428, runtime 8.0.34 and Coverlet Console 6.0.4. The measured Droplet revision was [1ccac4c](https://github.com/Hubert-Rybak/droplet/tree/1ccac4c).

## Median wall time

| Workload | Plain | Droplet | Coverlet | Time saved vs Coverlet |
| --- | ---: | ---: | ---: | ---: |
| startup | 94.2 ms | 759.6 ms | 1,214.0 ms | 37.4% |
| 20M calls | 177.9 ms | 984.5 ms | 1,728.7 ms | 43.1% |
| 1000 methods | 99.4 ms | 615.2 ms | 1,478.2 ms | 58.4% |
| xUnit | 2,993.3 ms | 3,824.3 ms | 4,241.2 ms | 9.8% |

Each workload starts a fresh process. The timer starts before launch and stops after exit, so the numbers include process startup, any staging, instrumentation, the target itself, report writing and cleanup. Restore, build and the harness's report checks are outside the timer. Plain runs use the same target without coverage. Both collectors select the same library and write Cobertura XML. The harness runs on disposable build outputs because Coverlet instruments in place.

One warm-up per tool precedes nine recorded rounds. The starting tool rotates each round. The last column is 1 − (Droplet median / Coverlet median). No samples were trimmed. Reported times are medians of total duration, without subtracting the plain run.

## What ran

| Workload | Target | Expected lines | Expected branches |
| --- | --- | ---: | ---: |
| startup | One successful price calculation | 2/4 | 1/2 |
| 20M calls | Same target with 20 million additional calls and a checked sum | 2/4 | 1/2 |
| 1000 methods | Generated library with a conditional in each method, all invoked once | 2,000/3,000 | 1,000/2,000 |
| xUnit | One xUnit fact via `dotnet vstest` | 2/4 | 1/2 |

A nonzero process status or any discrepancy in the four XML counters stops the run. Comparing totals is a sanity check. The [integration tests](../tests/integration.py) separately assert individual lines, branch outcomes and test exit behavior.

The worker was noisy. Droplet's xUnit times ranged from 2.65 to 5.02 seconds and Coverlet's from 2.84 to 5.14 seconds. Small differences can fall within run-to-run variation. The 1,000-method workload ran during a faster stretch than some startup samples. Compare tools within each row. These fixtures do not predict the speedup for a large test suite, a different SDK or a different runner.

## Reproduce

Use [revision 460e0d3](https://github.com/Hubert-Rybak/droplet/tree/460e0d3) for the original one-test fixture, benchmark scripts and measured CLI source. From its repository root with the [build prerequisites](../README.md#build-from-source) and Python 3.10+ installed, run the following.

```bash
./build.sh
tools=$(mktemp -d)
dotnet tool install --tool-path "$tools" coverlet.console --version 6.0.4
PATH="$tools:$PATH" python3 benchmarks/run.py --rounds 9 > /tmp/droplet.csv
python3 benchmarks/summary.py < /tmp/droplet.csv
```

Set `DOTNET_ROOT` to your SDK directory if the Coverlet app host cannot locate the runtime. The harness writes CSV to standard output and progress to standard error. Use `--rounds 1` for a smoke test.

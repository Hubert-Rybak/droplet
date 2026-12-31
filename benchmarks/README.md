# Timing the complete CLI

See [five open-source .NET suites](real) for the Droplet 0.3.0 comparison, per-line and per-branch checks, and reproduction commands.

## Droplet 0.3.0 fixtures

[Raw samples](results.csv) · [Harness](run.py) · [Summary](summary.py)

These are elapsed times on a shared Linux x64 worker with an AMD EPYC 9V74, a four-CPU quota and 16 GiB of RAM. The build used Blood 0.0.28 with a generic CPU target, .NET SDK 8.0.428, runtime 8.0.34 and Coverlet Console 6.0.4. The measured Droplet revision was [7a3c846](https://github.com/Hubert-Rybak/droplet/tree/7a3c846918551c10a094ebf9c7fb1b28c86b48c7).

## Median wall time

| Workload | Plain | Droplet | Coverlet | Time saved vs Coverlet |
| --- | ---: | ---: | ---: | ---: |
| startup | 75.9 ms | 144.4 ms | 897.3 ms | 83.9% |
| 20M calls | 93.7 ms | 136.8 ms | 983.2 ms | 86.1% |
| 1000 methods | 91.4 ms | 202.4 ms | 1,217.3 ms | 83.4% |
| xUnit | 2,197.7 ms | 2,335.1 ms | 2,934.8 ms | 20.4% |

Each workload starts a fresh process. The timer starts before launch and stops after exit, so the numbers include process startup, any staging, instrumentation, the target itself, report writing and cleanup. Restore, build and the harness's report checks are outside the timer. Plain runs use the same target without coverage. Both collectors select the same library and write Cobertura XML. Coverlet uses `--single-hit` for binary hit status. The harness runs on disposable build outputs because Coverlet instruments in place.

One warm-up per tool precedes 12 recorded rounds. The starting tool rotates each round. The last column is 1 − (Droplet median / Coverlet median). No samples were trimmed. Reported times are medians of total duration, without subtracting the plain run.

## What ran

| Workload | Target | Expected lines | Expected branches |
| --- | --- | ---: | ---: |
| startup | One successful price calculation | 2/4 | 1/2 |
| 20M calls | Same target with 20 million additional calls and a checked sum | 2/4 | 1/2 |
| 1000 methods | Generated library with a conditional in each method, all invoked once | 2,000/3,000 | 1,000/2,000 |
| xUnit | Two xUnit facts via `dotnet vstest` | 2/4 | 1/2 |

A nonzero process status or any discrepancy in the XML totals, line hits, condition counts or rates stops the run. The [integration tests](../tests/integration.py) separately assert individual branch outcomes and test exit behavior.

On xUnit, Droplet times ranged from 1.79 to 2.99 seconds and Coverlet times from 2.42 to 3.40 seconds. Compare tools within each row. These fixtures do not predict the speedup for a large test suite, a different SDK or a different runner.

The [original 0.1.0 measurements](https://github.com/Hubert-Rybak/droplet/tree/27f178b21a21b6dfdebe7246d283abf36f44e1f8/benchmarks) remain available for the figures in the demo. The current xUnit fixture has an extra fact, and Coverlet used its default hit counting in the original run.

## Reproduce

From the repository root with the [build prerequisites](../README.md#build-from-source) and Python 3.10+ installed, run the following.

```bash
./build.sh
tools=$(mktemp -d)
dotnet tool install --tool-path "$tools" coverlet.console --version 6.0.4
PATH="$tools:$PATH" python3 benchmarks/run.py --rounds 12 > /tmp/droplet.csv
python3 benchmarks/summary.py < /tmp/droplet.csv
```

Set `DOTNET_ROOT` to your SDK directory if the Coverlet app host cannot locate the runtime. The harness writes CSV to standard output and progress to standard error. Use `--rounds 1` for a smoke test.

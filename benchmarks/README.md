# Droplet benchmarks

[Five open-source test suites](real/README.md) measure the full cost of coverage on .NET 10 and .NET 8. The small workloads below isolate startup, a hot method, a large symbol map and the VSTest host.

## Small .NET 10 workloads

Median wall time over 12 timed runs per command. Lower is faster.

| Workload | Plain | Droplet | Coverlet | Time saved vs Coverlet |
| --- | ---: | ---: | ---: | ---: |
| startup | 72.0 ms | 154.9 ms | 1,280.0 ms | 87.9% |
| 20M calls | 130.3 ms | 187.6 ms | 1,526.1 ms | 87.7% |
| 1000 methods | 82.1 ms | 200.7 ms | 1,615.2 ms | 87.6% |
| xUnit | 2,727.5 ms | 3,201.0 ms | 4,363.3 ms | 26.6% |

[Raw samples](results.csv) · [Runner](run.py) · [Recalculate the table](summary.py)

- **startup** runs a console application that calls [`Quote.Price`](../tests/Ledger/Quote.cs) once and checks its return value.
- **20M calls** uses the [same driver](../tests/Runner/Program.cs) with an additional 20 million calls and verifies their sum.
- **1000 methods** generates a library with a distinct conditional in each method. The driver takes one of the two outcomes in all 1,000 methods.
- **xUnit** runs the prebuilt [test suite](../tests/Suite) through `dotnet vstest` and collects coverage for `Ledger.dll`.

Plain runs the same command without coverage. Droplet 0.4.0 and Coverlet Console 10.1.1 each measure one assembly and write a Cobertura report. Coverlet uses `--single-hit`. The two tools must agree on every line’s hit state, line-level branch counts and expected totals, including **2,000/3,000 lines and 1,000/2,000 branches** in the generated library. A disagreement or a failing command stops the benchmark.

Each workload has one untimed warm-up per tool. The order rotates after each round, giving all three tools four turns in every position. Each observation starts a fresh process. The timer includes startup, instrumentation, the child process, report writing and cleanup. Restore, compilation and the harness’s XML checks happen outside the timer.

The measurements used the same Linux x64 host as the [upstream comparisons](real/README.md#how-the-runs-work), Blood 0.0.29, .NET SDK 10.0.405 and runtime 10.0.16. Rebuilding with Blood 0.0.30 produced the same CLI bytes on this host. Scheduling noise can dominate a short process. Use the larger suites to estimate CI costs.

## Reproduce

From the repository root, [build Droplet](../README.md#build-from-source) and install Python 3.10+.

```bash
work=$(mktemp -d)
dotnet tool install --tool-path "$work/tools" coverlet.console --version 10.1.1 --framework net10.0
PATH="$work/tools:$PATH" python3 benchmarks/run.py --rounds 12 > "$work/results.csv"
python3 benchmarks/summary.py < "$work/results.csv"
```

To print the published table without executing .NET code, run `python3 benchmarks/summary.py < benchmarks/results.csv`.

# Droplet in 40 seconds

The [film with sound](droplet.mp4) pairs the CLI with an original instrumental score. The [silent preview](demo.webp) shows the same steps.

| Time | What happens |
| --- | --- |
| 0–6 s | A falling drop sends out concentric waves. The title asks “What did your tests touch?” |
| 6–10 s | Calling [`Quote.Price(4)`](../tests/Ledger/Quote.cs) takes the normal return. The negative-count exception stays dark. |
| 10–17 s | The [runner](../tests/Runner/Program.cs) covers two of four lines and one of two branch outcomes. The 100% branch gate fails with exit code 3. |
| 17–20 s | With `negative`, the runner also calls `Quote.Price(-1)` and catches the expected exception. Both outcomes are covered. The gate passes and the command exits 0. |
| 20–26 s | A grid lights up as processes write to the same shared hit map. Each probe writes one byte. |
| 26–32 s | AutoMapper takes **8.75 s** with Droplet 0.4.0 and **9.48 s** with Coverlet Console 10.1.1. |
| 32–36 s | MediatR takes **23.62 s** with Droplet and **24.99 s** with Coverlet. |
| 36–40 s | The Droplet mark, Blood credit and repository address appear. |

The two timing cards show median wall time over 24 runs per tool on .NET 10, including test execution and Cobertura output. See the [full benchmark](../benchmarks/real/README.md) for all five projects, plain test times and every sample.

## Try the branch gate

[Install Droplet](../README.md#quick-start) and run these commands from the repository root with .NET SDK 10.0.405.

```bash
dotnet build tests/Runner -c Release -f net10.0 -p:TargetFrameworks=net10.0
cd tests/Runner/bin/Release/net10.0

# Only the normal return runs. Expect exit code 3.
droplet Runner.dll --include Ledger.dll --min-branch 100 -- dotnet @target

# Exercise the exception too. Expect exit code 0.
droplet Runner.dll --include Ledger.dll --min-branch 100 -- dotnet @target negative
```

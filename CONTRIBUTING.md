# Contributing to Droplet

Start with the [build instructions](README.md#build-from-source). Run the following from the repository root before submitting a coverage change.

```sh
blood check
blood lint
blood test
./build.sh
python3 tests/integration.py
dotnet tool install --tool-path /tmp/droplet-tools coverlet.console --version 6.0.4
PATH="/tmp/droplet-tools:$PATH" python3 tests/compare.py
```

The last check runs a small [fixture](tests/Decisions/Prices.cs) in Debug and Release against Coverlet. For changes to coverage semantics, run the [pinned upstream suites](benchmarks/real) with `--rounds 0` to audit every line and branch without collecting timings.

For a bug report, include the SDK version, Debug or Release configuration, PDB kind, a small source example and the command you ran. Describe the lines or outcomes you expected to hit. Remove private paths and proprietary code before sharing a report.

## Where to make changes

| File | Responsibility |
| --- | --- |
| [main.blood](main.blood) | Parse options, own the temp directory, stage and launch the target, preserve exit status and publish reports. |
| [adapter/Program.cs](adapter/Program.cs) | Open managed assemblies and symbols, insert probes and serialize their locations. |
| [adapter/Branches.cs](adapter/Branches.cs) | Identify source decisions and filter compiler-generated control flow. |
| [adapter/Projection.cs](adapter/Projection.cs) | Establish line ownership before merging generated methods. |
| [map.blood](map.blood) | Decode the versioned probe map without interpreting assembly metadata. |
| [coverage.blood](coverage.blood) | Merge overlapping spans, count branch outcomes, evaluate exact thresholds and format output. |

## Invariants worth testing

1. **The build output stays intact.** All assembly and symbol rewrites happen under the per-run temporary root. The test command must consume the staged path, even when the path contains spaces. Separate invocations share no hit file.
2. **Instrumentation preserves control flow.** A jump to a probed instruction must enter its first probe. Try, handler and filter boundaries must move with the corresponding instruction, including exclusive ends. The default mode instruments destinations, even when several paths converge. In edge mode each path needs its own landing pad. Test both modes with a shared destination.
3. **Probes preserve the evaluation stack.** A probe loads the mapped base address, adds its byte offset and stores one. The injected static field holds the mapped view for the assembly lifetime. Multiple writes to the same byte are idempotent. Process lifetime and worker synchronization belong to the runner.
4. **Probe indices agree across modules.** The adapter writes a single map and zero-initialized hit file. In the little-endian `DRP2` format the magic is followed by a 32-bit document count. Each document is two UTF-8 strings (module and path), each preceded by a 32-bit byte length. Each probe starts with three 32-bit values (zero-based document index, first line, last line) and a one-byte edge flag. An edge adds four 32-bit values (original IL offset, destination offset, path and ordinal) plus one byte indicating whether Cobertura lists it on the line. All outcomes contribute to gates and the optional JSON report. Record *i* owns byte *i* in the hit file. Change the magic if the layout changes.
5. **Failures are observable.** The test exit code takes priority over coverage failures. Invalid data must fail the run. A missing or mismatched PDB must never produce a green, empty report.

Add pure logic checks beside the relevant Blood code. Use [the integration suite](tests/integration.py) for real IL behavior. Build both Debug and Release fixtures because the compiler can move or hide sequence points. When line numbers change, inspect the source before updating expected counts. Changes to probe cost should include [reproducible measurements](benchmarks/real).

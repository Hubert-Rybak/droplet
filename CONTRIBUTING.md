# Contributing to Droplet

Start with the [build instructions](README.md#build-from-source). Run the following from the repository root before submitting a coverage change.

```sh
blood check
blood lint
blood test
./build.sh
python3 tests/integration.py
```

For a bug report, include the SDK version, Debug or Release configuration, PDB kind, a small source example and the command you ran. Describe the lines or outcomes you expected to hit. Remove private paths and proprietary code before sharing a report.

## Where to make changes

| File | Responsibility |
| --- | --- |
| [main.blood](main.blood) | Parse options, own the temp directory, stage and launch the target, preserve exit status and publish reports. |
| [adapter/Program.cs](adapter/Program.cs) | Open managed assemblies and symbols, insert probes and serialize their locations. |
| [map.blood](map.blood) | Decode the versioned probe map without interpreting assembly metadata. |
| [coverage.blood](coverage.blood) | Merge overlapping spans, count branch outcomes, evaluate exact thresholds and format output. |

## Invariants worth testing

1. **The build output stays intact.** All assembly and symbol rewrites happen under the per-run temporary root. The test command must consume the staged path, even when the path contains spaces. Separate invocations share no hit file.
2. **Instrumentation preserves control flow.** A jump to a probed instruction must enter its first probe. Try, handler and filter boundaries must move with the corresponding instruction, including exclusive ends. Conditional edges use separate landing pads so two switch entries that jump to one destination can be distinguished.
3. **Probes preserve the evaluation stack.** A probe loads the mapped base address, adds its byte offset and stores one. The injected static field holds the mapped view for the assembly lifetime. Multiple writes to the same byte are idempotent. Process lifetime and worker synchronization belong to the runner.
4. **Probe indices agree across modules.** The adapter writes a single map and zero-initialized hit file. In the little-endian `DRP1` format the magic is followed by a 32-bit document count. Each document is two UTF-8 strings (module and path), each preceded by a 32-bit byte length. Each remaining 13-byte record stores three 32-bit values (zero-based document index, first line, last line) and a one-byte edge flag. Record *i* owns byte *i* in the hit file. Change the magic if the layout changes.
5. **Failures are observable.** The test exit code takes priority over coverage failures. Invalid data must fail the run. A missing or mismatched PDB must never produce a green, empty report.

Add pure logic checks beside the relevant Blood code. Use [the integration suite](tests/integration.py) for real IL behavior. Build both Debug and Release fixtures because the compiler can move or hide sequence points. When line numbers change, inspect the source before updating expected counts. Changes to probe cost should include [reproducible measurements](benchmarks/README.md).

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

## Blood toolchain

The compiler version lives in [package.blood](package.blood). To test an upgrade, install the release with `blood toolchain install <version>` and run `blood toolchain use <version>` in the repository. Review the migration suggested by `blood rewrite --from <old> --to <version>` before editing the source.

Update the Linux x86-64 archive digest in [CI](.github/workflows/ci.yml) from the release’s `SHA256SUMS.txt`, check the runtime license in [THIRD-PARTY-NOTICES](THIRD-PARTY-NOTICES) and update the README. Keep each benchmark tied to the compiler that produced its binaries.

## Native adapter

The source build pins SDK 8.0.428 because the implicit Native AOT compiler and linker packages in [the lock file](adapter/packages.lock.json) track the SDK. When upgrading .NET, update the SDK in `global.json` and CI together, regenerate the lock file with `dotnet restore adapter --force-evaluate`, then rerun the comparison. The distributed adapter is a standalone executable. Droplet uses `dotnet --list-runtimes` to locate .NET 8 framework metadata for resolving the input assemblies.

The build emits IL2104 for Mono.Cecil 0.11.6. To inspect the individual warnings, publish a clean build with `-p:TrimmerSingleWarn=false`. They concern reflection-based symbol provider discovery and method lookup on generic declaring types. The adapter explicitly selects portable and embedded portable PDB providers and imports a fixed set of methods on non-generic types. Keep the warning visible and retest those paths when changing Cecil or the injected code.

## Where to make changes

| File | Responsibility |
| --- | --- |
| [main.blood](main.blood) | Parse options, own the temp directory, stage and launch the target, preserve exit status and publish reports. |
| [adapter/Program.cs](adapter/Program.cs) | Open managed assemblies and symbols, insert probes and remap control flow. |
| [adapter/ProbeMap.cs](adapter/ProbeMap.cs) | Allocate physical hit slots and serialize logical locations and aliases. |
| [adapter/Branches.cs](adapter/Branches.cs) | Identify source decisions and filter compiler-generated control flow. |
| [adapter/Projection.cs](adapter/Projection.cs) | Establish line ownership before merging generated methods. |
| [map.blood](map.blood) | Decode the versioned probe map without interpreting assembly metadata. |
| [coverage.blood](coverage.blood) | Merge overlapping spans, count branch outcomes, evaluate exact thresholds and format output. |

## Invariants worth testing

1. **The build output stays intact.** All assembly and symbol rewrites happen under the per-run temporary root. The test command must consume the staged path, even when the path contains spaces. Separate invocations share no hit file.
2. **Instrumentation preserves control flow.** A jump to a probed instruction must enter its first probe. Try, handler and filter boundaries must move with the corresponding instruction, including exclusive ends. The default mode instruments destinations, even when several paths converge. In edge mode each path needs its own landing pad. Test both modes with a shared destination.
3. **Probes preserve the evaluation stack.** A probe loads the mapped base address, adds its byte offset and stores one. The injected static field holds the mapped view for the assembly lifetime. Multiple writes to the same byte are idempotent. Process lifetime and worker synchronization belong to the runner.
4. **Only identical execution sites can share a store.** A sequence point and branch destinations at the same instruction can reuse one byte in destination mode. If one Coverlet key occurs at different sites, combine their hits only for that outcome. Never credit other points at those sites. Edge mode retains one private landing pad per path.
5. **Failures are observable.** The test exit code takes priority over coverage failures. Invalid data must fail the run. A missing or mismatched PDB must never produce a green, empty report.

Add pure logic checks beside the relevant Blood code. Use [the integration suite](tests/integration.py) for real IL behavior. Build both Debug and Release fixtures because the compiler can move or hide sequence points. When line numbers change, inspect the source before updating expected counts. Changes to probe cost should include [reproducible measurements](benchmarks/real).


## Probe map format

The adapter writes one little-endian `DRP3` map and a zero-filled hit file across all modules. Indices start at zero. Counts, indices, lengths, line numbers and IL offsets are unsigned 32-bit integers. Flags take one byte. Change the magic if the layout changes.

1. Write the four magic bytes, then the document count. Each document has two UTF-8 strings, module and path, each prefixed by its byte length.
2. Write the physical slot count, logical point count and alias count. The hit file has exactly one byte per slot.
3. For each point, write its slot, document index, first line, last line and edge flag. An edge adds the original IL offset, destination offset, path and ordinal, then a flag indicating whether Cobertura lists it on the line. All outcomes contribute to gates and the optional JSON report.
4. Each alias is a pair of point index and extra slot. The decoder takes the union of those hits with the point’s primary slot. Only edges may have aliases.

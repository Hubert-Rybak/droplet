# Contributing to Droplet

Start with the [build instructions](README.md#build-from-source). For the full test suite install .NET SDKs 8.0.428 and 10.0.405 side by side. From the repository root, run these checks before submitting a coverage change.

```sh
blood check
blood lint
blood test
./build.sh
python3 tests/integration.py
tools=$(mktemp -d)
for version in 6.0.4 10.0.0 10.0.1 10.1.0 10.1.1; do
  ref="$tools/net8-$version"
  dotnet tool install --tool-path "$ref" coverlet.console --version "$version" --framework net8.0
  PATH="$ref:$PATH" python3 tests/compare.py
done
dotnet tool install --tool-path "$tools/v10" coverlet.console --version 10.1.1 --framework net10.0
PATH="$tools/v10:$PATH" python3 tests/net10/verify.py
```

The [.NET 8 fixture](tests/Decisions/Prices.cs) compares Debug and Release assemblies with all five Console releases, including a property getter and initializer that share a source line. The [.NET 10 checks](tests/net10/verify.py) exercise all four XPlat releases from 10.0.0 through 10.1.1, a test filter, embedded symbols, source mapping, ASP.NET metadata and a runtime list containing only .NET 10. Console checks cover unreachable decisions and jumps immediately before a try block in a Release loop. For changes to coverage semantics, also run the [pinned upstream suites](benchmarks/real) with `--rounds 0`.

For a bug report, include the SDK version, Debug or Release configuration, PDB kind, a small source example and the command you ran. Describe the lines or outcomes you expected to hit. Remove private paths and proprietary code before sharing a report.

## Blood toolchain

The compiler version lives in [package.blood](package.blood). To test an upgrade, install the release with `blood toolchain install <version>` and run `blood toolchain use <version>` in the repository. Review the migration suggested by `blood rewrite --from <old> --to <version>` before editing the source.

Update the Linux x86-64 archive digest in [CI](.github/workflows/ci.yml) from the release’s `SHA256SUMS.txt`, check the runtime license in [THIRD-PARTY-NOTICES](THIRD-PARTY-NOTICES) and update the README. Keep each benchmark tied to the compiler that produced its binaries.

## Native adapter

The source build pins SDK 10.0.405 because the implicit Native AOT compiler and linker packages in [the lock file](adapter/packages.lock.json) track the SDK. When upgrading .NET, update the SDK in `global.json`, CI and `benchmarks/real/run.py` together, regenerate the lock file with `dotnet restore adapter --force-evaluate`, then rerun the comparison. The distributed adapter is a standalone executable. Droplet uses the target runtime configuration and `dotnet --list-runtimes` to locate .NET 8 or .NET 10 metadata. Cecil imports the probe helper methods by reflection, so the adapter binds newly imported framework references to the target runtime. Test those references on the oldest supported runtime after a toolchain change.

The build emits IL2104 for Mono.Cecil 0.11.6. To inspect the individual warnings, publish a clean build with `-p:TrimmerSingleWarn=false`. The project treats only the third-party trim summary as a warning when compiling native code. Individual trim diagnostics are errors by default. They concern reflection-based symbol provider discovery and method lookup on generic declaring types. The adapter explicitly selects portable and embedded portable PDB providers and imports a fixed set of methods on non-generic types. Keep the warning visible and retest those paths when changing Cecil or the injected code.

### Measuring preparation

Use `--timings` to separate staging, test execution and reporting in a normal run. The [native profile](benchmarks/real/README.md#native-preparation-profile) samples the helper directly. Measure full CLI runs separately with the profiler disabled.

The helper writes selected DLLs and symbols directly into the temporary tree. On a multicore machine with at least 16 directory entries it copies unrelated files concurrently. Only the main thread touches Cecil and the probe map. Wait for the copy to finish, including on failure. The parent can then safely start the tests or delete the temporary tree.

For at least 128 KiB of selected IL images and 1 GiB of available GC memory, the helper requests a 96 MiB no-GC budget during preparation. A refused or exhausted budget leaves normal collection enabled. This trades temporary peak memory for less copying of live metadata. The helper exits before the test command starts.

## Where to make changes

| File | Responsibility |
| --- | --- |
| [main.blood](main.blood) | Parse options, own the temp directory, stage and launch the target, preserve exit status and publish reports. |
| [adapter/Program.cs](adapter/Program.cs) | Open managed assemblies and symbols, insert probes and remap control flow. |
| [adapter/Frameworks.cs](adapter/Frameworks.cs) | Resolve metadata for the target runtime. |
| [adapter/CoverletProfile.cs](adapter/CoverletProfile.cs) | Parse XPlat settings, match filters and resolve source paths. |
| [adapter/ModuleSelection.cs](adapter/ModuleSelection.cs) and [MemberSelection.cs](adapter/MemberSelection.cs) | Select instrumentable assemblies, types, methods and source spans. |
| [adapter/ProbeMap.cs](adapter/ProbeMap.cs) | Allocate physical hit slots and serialize logical locations and aliases. |
| [adapter/Branches.cs](adapter/Branches.cs) | Identify source decisions and filter compiler-generated control flow. |
| [adapter/Projection.cs](adapter/Projection.cs) | Establish line ownership before merging generated methods. |
| [map.blood](map.blood) | Decode the versioned probe map without interpreting assembly metadata. |
| [coverage.blood](coverage.blood) | Merge overlapping spans, count branch outcomes, evaluate exact thresholds and format output. |

## Invariants worth testing

1. **The build output stays intact.** All assembly and symbol rewrites happen under the per-run temporary root. The test command must consume the staged path, even when the path contains spaces. Separate invocations share no hit file.
2. **Instrumentation preserves control flow.** A jump to a probed instruction must enter its first probe. Try, handler and filter boundaries must move with the corresponding instruction, including exclusive ends. Coverlet 10 can split a taken jump from a fall-through arrival at the same destination. Never append a jump pad across a protected region. A loop with an open-ended finally may need a counter next to the branch. In edge mode each path needs its own landing pad. Test both modes with a shared destination.
3. **Probes preserve the evaluation stack.** A probe loads the mapped base address, adds its byte offset and stores one. The injected static field holds the mapped view for the assembly lifetime. Multiple writes to the same byte are idempotent. Process lifetime and worker synchronization belong to the runner.
4. **Only identical execution sites can share a store.** A sequence point and branch destinations at the same instruction can reuse one byte when the compatibility rules count all arrivals. A split jump needs an independent byte. If one Coverlet key occurs at different sites, combine their hits only for that outcome. Never credit other points at those sites. Edge mode retains one private landing pad per path.
5. **Failures are observable.** The test exit code takes priority over coverage failures. Invalid data must fail the run. A missing or mismatched PDB must never produce a green, empty report.

Add pure logic checks beside the relevant Blood code. Use [the integration suite](tests/integration.py) for real IL behavior. Build both Debug and Release fixtures because the compiler can move or hide sequence points. When line numbers change, inspect the source before updating expected counts. Changes to probe cost should include [reproducible measurements](benchmarks/real).

## Probe map format

The adapter writes one little-endian `DRP4` map and a zero-filled hit file across all modules. Indices start at zero. Counts, indices, lengths, line numbers and IL offsets are unsigned 32-bit integers. Flags take one byte. Change the magic if the layout changes.

1. Write the four magic bytes, then the document count. Each document has two UTF-8 strings, module and path, each prefixed by its byte length. An empty path with no probes preserves a selected package whose members were all excluded.
2. Write the physical slot count, logical point count and alias count. The hit file has exactly one byte per slot.
3. For each point, write its slot, document index, first line, last line and edge flag. An edge adds the original IL offset, destination offset, path and ordinal, then the source ownership and reachability flags. Only reachable outcomes contribute to gates. JSON preserves all outcomes and marks the ones listed in Cobertura.
4. Each alias is a pair of point index and extra slot. The decoder takes the union of those hits with the point’s primary slot. Only edges may have aliases.

"""Time complete CLI processes and validate every report before accepting a sample."""
import argparse
import csv
import os
from pathlib import Path
import platform
from statistics import median
import subprocess
import sys
import tempfile
from time import perf_counter_ns

from real.parity import check_equal, read_xml

ROOT = Path(__file__).resolve().parents[1]
os.chdir(ROOT / "tests/net10")
os.environ.update(DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
os.environ.setdefault("VSTEST_TESTHOST_SHUTDOWN_TIMEOUT", "5000")


def build(project):
    # The plural property also applies to every ProjectReference on restore.
    subprocess.run(["dotnet", "build", project, "-c", "Release", "-f", "net10.0",
                    "-p:TargetFrameworks=net10.0"], check=True, stdout=sys.stderr)


def large_fixture(folder):
    # A bigger symbol map, including a large number of cold paths.
    lib = folder / "Rules"
    app = folder / "Driver"
    lib.mkdir()
    app.mkdir()
    (lib / "Rules.csproj").write_text((ROOT / "tests/Ledger/Ledger.csproj").read_text().replace("net8.0", "net10.0"))
    (app / "Driver.csproj").write_text(
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
        '<TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup>'
        '<ProjectReference Include="../Rules/Rules.csproj"/></ItemGroup></Project>')
    (lib / "Rules.cs").write_text("public static class Rules {\n" + "".join(
        f"public static int Price{i}(int n) {{\n if (n < 0)\n  return -1;\n return n + {i};\n}}\n"
        for i in range(1000)) + "}\n")
    (app / "Program.cs").write_text("int sum = 0;\n" + "".join(
        f"sum += Rules.Price{i}(1);\n" for i in range(1000)) +
        "return sum == 500500 ? 0 : 1;\n")
    build(app)
    return app / "bin/Release/net10.0/Driver.dll"


def measure(work, dll, module, command, expected, rounds):
    print(work, file=sys.stderr, flush=True)
    target = str(dll)
    plain = [target if x == "@target" else x for x in command]
    out = Path(tmp) / "bench-report.xml"
    commands = {
        "plain": plain,
        "droplet": [ROOT / "dist/droplet", target, "--include", module + ".dll", "--output",
                    str(out), "--", *command],
        "coverlet": ["coverlet", target, "--target", "dotnet", "--targetargs",
                     subprocess.list2cmdline(plain[1:]), "--include", f"[{module}]*",
                     "--single-hit", "--format", "cobertura", "--output", str(out)],
    }
    names = list(commands)
    samples = {k: [] for k in names}
    reference = None
    for i in range(rounds + 1):
        for name in names[i % 3:] + names[:i % 3]:
            out.unlink(missing_ok=True)
            start = perf_counter_ns()
            result = subprocess.run(commands[name], stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
            elapsed = (perf_counter_ns() - start) / 1e6
            if result.returncode:
                raise RuntimeError(result.stdout.decode(errors="replace"))
            if name != "plain":
                report = read_xml(out, ROOT, module)
                check_equal(f"{work}/{name} totals", expected, report.totals)
                if reference is None:
                    reference = report
                check_equal(f"{work}/{name} lines", reference.lines, report.lines)
                check_equal(f"{work}/{name} conditions", reference.conditions, report.conditions)
                out.unlink()
            if i:
                samples[name].append(elapsed)
                writer.writerow([work, i, name, f"{elapsed:.3f}"])
                sys.stdout.flush()
    print({k: round(median(v), 1) for k, v in samples.items()}, file=sys.stderr)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--rounds", type=int, default=12)
    args = parser.parse_args()
    if args.rounds < 1:
        parser.error("--rounds must be positive")
    print(platform.platform(), file=sys.stderr)
    for tool in ["dotnet", "coverlet", ROOT / "dist/droplet"]:
        subprocess.run([tool, "--version"], check=True, stdout=sys.stderr)
    for project in ["Runner", "Suite"]:
        build(ROOT / "tests" / project)
    writer = csv.writer(sys.stdout, lineterminator="\n")
    writer.writerow(["workload", "round", "tool", "milliseconds"])
    runner = ROOT / "tests/Runner/bin/Release/net10.0/Runner.dll"
    suite = ROOT / "tests/Suite/bin/Release/net10.0/Suite.dll"
    with tempfile.TemporaryDirectory() as tmp:
        large = large_fixture(Path(tmp))
        measure("startup", runner, "Ledger", ["dotnet", "@target"], (2, 4, 1, 2), args.rounds)
        measure("20M calls", runner, "Ledger", ["dotnet", "@target", "hot"], (2, 4, 1, 2), args.rounds)
        measure("1000 methods", large, "Rules", ["dotnet", "@target"], (2000, 3000, 1000, 2000), args.rounds)
        measure("xUnit", suite, "Ledger", ["dotnet", "vstest", "@target"], (2, 4, 1, 2), args.rounds)

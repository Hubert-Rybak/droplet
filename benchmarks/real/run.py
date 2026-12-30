"""Audit coverage, then time full CLI invocations on pinned upstream tests."""
import argparse
from collections import Counter
import csv
from hashlib import sha256
from itertools import permutations
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
from time import perf_counter_ns
from xml.etree import ElementTree as ET

from parity import check_equal, compare, digest, read_xml

HERE = Path(__file__).resolve().parent
DROPLET = HERE.parents[1] / "dist/droplet"
PROJECTS = {p["repo"].split("/")[-1]: p
            for p in json.loads((HERE / "projects.json").read_text())}
TOOLS = ("plain", "droplet", "coverlet")
SUMMARY = re.compile(r"Passed!\s+- Failed:\s+(\d+), Passed:\s+(\d+), "
                     r"Skipped:\s+(\d+), Total:\s+(\d+)")


def output(*args, cwd=None):
    return subprocess.check_output(args, cwd=cwd, text=True).strip()


def orders(tools):
    """All permutations. Each block gives every tool one turn in each position."""
    for tail in permutations(range(1, len(tools))):
        for offset in range(len(tools)):
            yield tuple(tools[(index + offset) % len(tools)] for index in (0, *tail))


def prepare(work, name, reuse):
    """Use a disposable clone. Coverlet modifies assemblies in place."""
    project = PROJECTS[name]
    repo = work / name
    if not reuse:
        subprocess.run(["git", "-c", "advice.detachedHead=false", "clone", "--quiet", "--depth", "1", "--branch", project["tag"],
                        "https://github.com/" + project["repo"] + ".git", repo], check=True)
    check_equal(name, project["commit"], output("git", "rev-parse", "HEAD", cwd=repo))
    if not reuse:
        if name == "AutoMapper":
            # 13.0.0 ships lib/net6.0 only. This affects the API compatibility check.
            script = repo / "src/AutoMapper/ApiCompat/PreBuild.sh"
            script.chmod(0o755)
            script.write_text(script.read_text().replace("lib/netstandard2.1/", "lib/net6.0/"))
        subprocess.run(["dotnet", "build", project["project"], "-c", "Release", "-f",
                        "net8.0", "-m:2", "-v:q"], cwd=repo, check=True)
    changed = output("git", "diff", "--name-only", "HEAD", cwd=repo).splitlines()
    allowed = {"src/AutoMapper/ApiCompat/PreBuild.sh",
               "src/AutoMapper/ApiCompatBaseline.txt"} if name == "AutoMapper" else set()
    check_equal("unexpected changes", [], sorted(set(changed) - allowed))
    folder = repo / project["project"] / "bin/Release/net8.0"
    if name == "MediatR":
        # Registration tests modify shared static configuration.
        (folder / "xunit.runner.json").write_text(json.dumps({
            "parallelizeTestCollections": False, "maxParallelThreads": 1}))
    dll = folder / (project["suite"] + ".dll")
    if not dll.is_file():
        raise FileNotFoundError(dll)
    return repo, dll, project["module"]


def binaries(folder):
    return {f.name: sha256(f.read_bytes()).hexdigest() for f in folder.iterdir()
            if f.suffix in (".dll", ".json", ".pdb") and f.is_file()}


def command(tool, dll, module, dest, audit, baseline=None):
    extra = ["--logger:trx;LogFileName=tests.trx", f"--ResultsDirectory:{dest}"] if audit else []
    if tool == "plain":
        return ["dotnet", "vstest", dll, *extra]
    if tool in ("droplet", "previous"):
        reports = ["--branch-report", dest / "branches.json"] if audit else []
        return [DROPLET if tool == "droplet" else baseline, dll, "--include", module + ".dll",
                "--output", dest / "coverage.cobertura.xml", *reports,
                "--", "dotnet", "vstest", "@target", *extra]
    args = subprocess.list2cmdline(["vstest", str(dll), *extra])
    # Some portable PDBs use the virtual path /_/. Do not drop those assemblies.
    reports = ["--format", "json"] if audit else []
    return ["coverlet", dll, "--target", "dotnet", "--targetargs", args,
            "--include", f"[{module}]*", "--single-hit",
            "--exclude-assemblies-without-sources", "None",
            "--format", "cobertura", *reports, "--output", str(dest) + os.sep]


def invoke(inputs, tool, dest, original, audit, baseline=None):
    repo, dll, module = inputs
    dest.mkdir(parents=True)
    cmd = command(tool, dll, module, dest, audit, baseline)
    log = dest / "run.log"
    # Drain a pipe during the run, avoiding waitpid timeout polling in Python.
    start = perf_counter_ns()
    result = subprocess.run(cmd, cwd=repo, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=300)
    ms = (perf_counter_ns() - start) / 1e6
    log.write_bytes(result.stdout)
    check_equal(f"{tool} left modified inputs", original, binaries(dll.parent))
    matches = SUMMARY.findall(log.read_text())
    if result.returncode or len(matches) != 1:
        raise RuntimeError(f"{repo.name} {tool} exited {result.returncode}. See {log}")
    failed, passed, skipped, total = map(int, matches[0])
    if not passed or failed or total != passed + skipped:
        raise ValueError(f"Unexpected test results in {log}")
    report = None if tool == "plain" else read_xml(dest / "coverage.cobertura.xml", repo, module)
    return ms, (passed, skipped), report


def case_name(name):
    # xUnit display names include Guid.NewGuid() and DateTime.Now inputs.
    name = re.sub(r"\b[\da-f]{8}-(?:[\da-f]{4}-){3}[\da-f]{12}\b", "<guid>", name, flags=re.I)
    return re.sub(r"\b\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d+(Z|[+-]\d\d:\d\d)", "<timestamp>", name)


def cases(trx):
    results = ET.parse(trx).findall("./{*}Results/{*}UnitTestResult")
    if not results:
        raise ValueError(f"No test cases found in {trx}")
    return Counter((case_name(r.attrib["testName"]), r.attrib["outcome"]) for r in results)


def audit(inputs, dest, original, baseline=None):
    reports = {}
    counts = {}
    tests = {}
    for tool in (*TOOLS, "previous") if baseline else TOOLS:
        _, counts[tool], reports[tool] = invoke(inputs, tool, dest / tool, original, True, baseline)
        tests[tool] = cases(dest / tool / "tests.trx")
        check_equal(f"{tool} tests", counts["plain"], counts[tool])
        check_equal(f"{tool} test names and results", tests["plain"], tests[tool])
    repo, _, module = inputs
    stats = compare(repo, module, reports["coverlet"], reports["droplet"],
                    dest / "coverlet/coverage.json", dest / "droplet/branches.json")
    if baseline:
        previous = compare(repo, module, reports["coverlet"], reports["previous"],
                           dest / "coverlet/coverage.json", dest / "previous/branches.json")
        check_equal("previous Droplet coverage", stats, previous)
    stats["passed"], stats["skipped"] = counts["plain"]
    stats["test_cases_sha256"] = digest(tests["plain"])
    return stats, counts["plain"], reports["coverlet"]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--work", type=Path, required=True, help="directory for disposable checkouts and logs")
    parser.add_argument("--out", type=Path, required=True, help="new directory for timings and audit results")
    parser.add_argument("--reuse", action="store_true", help="reuse previously built, pinned checkouts in --work")
    parser.add_argument("--only", action="append", choices=PROJECTS, help="choose one or more suites")
    parser.add_argument("--rounds", type=int, default=12, help="rounds per suite, 0 to audit only")
    parser.add_argument("--baseline", type=Path, help="also audit and time a previous Droplet executable")
    args = parser.parse_args()
    if args.rounds < 0:
        parser.error("--rounds must be nonnegative")
    os.environ.update(DOTNET_CLI_UI_LANGUAGE="en-US", DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
    work = args.work.resolve()
    work.mkdir(parents=True, exist_ok=True)
    logs = Path(tempfile.mkdtemp(dir=work, prefix="reports-"))
    print(f"Reports and logs in {logs}", flush=True)
    args.out.mkdir(parents=True)
    versions = {"dotnet_sdk": output("dotnet", "--version"),
                "dotnet_runtimes": [r.split()[1] for r in output("dotnet", "--list-runtimes").splitlines()
                                    if r.startswith("Microsoft.NETCore.App ")],
                "droplet": output(DROPLET, "--version"), "coverlet": output("coverlet", "--version")}
    if not versions["coverlet"].startswith("6.0.4."):
        parser.error("install coverlet.console 6.0.4")
    baseline = args.baseline.resolve() if args.baseline else None
    if baseline:
        versions["previous"] = output(baseline, "--version")
    tools = (*TOOLS, "previous") if baseline else TOOLS
    schedule = list(orders(tools))
    print(versions, flush=True)
    builds = {name: prepare(work, name, args.reuse) for name in (args.only or PROJECTS)}
    for repo, _, _ in builds.values():
        check_equal(f"{repo.name} SDK", versions["dotnet_sdk"], output("dotnet", "--version", cwd=repo))
    stats = {}
    data = {"versions": versions, "rounds": args.rounds, "order": "balanced", "projects": stats}
    with (args.out / "results.csv").open("x", newline="") as stream:
        csv_file = csv.writer(stream, lineterminator="\n")
        csv_file.writerow(["project", "round", "position", "tool", "milliseconds"])
        for name, inputs in builds.items():
            original = binaries(inputs[1].parent)
            print(f"{name} · auditing tests and coverage", flush=True)
            record, expected, reference = audit(inputs, logs / name / "audit", original, baseline)
            stats[name] = record
            record["commit"] = PROJECTS[name]["commit"]
            record["test_dll_sha256"] = original[inputs[1].name]
            record["module_dll_sha256"] = original[inputs[2] + ".dll"]
            print(f"{name} · {expected} passed/skipped, lines and branches {reference.totals}", flush=True)
            for i in range(args.rounds):
                order = schedule[i % len(schedule)]
                for pos, tool in enumerate(order, 1):
                    dest = logs / name / str(i + 1) / tool
                    ms, counts, report = invoke(inputs, tool, dest, original, False, baseline)
                    check_equal(f"{dest} tests", expected, counts)
                    if report is not None:
                        check_equal(f"{dest} line hits", reference.lines, report.lines)
                        check_equal(f"{dest} branch counts", reference.conditions, report.conditions)
                        check_equal(f"{dest} totals", reference.totals, report.totals)
                    print(f"{name} {i+1}/{args.rounds} {tool} {ms:.1f} ms", flush=True)
                    csv_file.writerow([name, i + 1, pos, tool, f"{ms:.3f}"])
                    stream.flush()
            (args.out / "audit.json").write_text(json.dumps(data, indent=2) + "\n")


if __name__ == "__main__":
    main()

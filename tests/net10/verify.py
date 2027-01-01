"""Use the published Coverlet Console and XPlat collector as independent oracles."""
import json
import os
import re
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
from xml.etree import ElementTree as ET

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(ROOT / "benchmarks/real"))
from parity import check_equal, compare, read_xml
from run import COVERLET_10, DROPLET, audit, binaries, configure, output

SETTINGS = HERE / "coverage.runsettings"


def execute(*args, expected=0, env=None):
    result = subprocess.run(args, cwd=HERE, capture_output=True, text=True, timeout=180, env=env)
    if result.returncode != expected:
        raise RuntimeError(f"{args} returned {result.returncode}\n{result.stdout}\n{result.stderr}")
    return result.stdout + result.stderr


def collector(suite, config, version, work):
    original = binaries(suite.parent)
    ref = work / "collector"
    result = execute("dotnet", "test", "Suite", "-c", config, "--framework", "net10.0",
                     "--no-build", "--no-restore", "-p:CollectorVersion=" + version,
                     "--settings", SETTINGS, "--collect", "XPlat Code Coverage",
                     "--results-directory", ref)
    assert "Passed!" in result, result
    [xml] = ref.glob("*/coverage.cobertura.xml")
    detail = work / "branches.json"
    report = work / "coverage.cobertura.xml"
    options = ["--settings", SETTINGS, "--output", report, "--branch-report", detail]
    if version != "10.1.1":
        options += ["--coverlet-version", version]
    result = execute(DROPLET, suite, *options)
    assert "Passed!" in result and re.search(r"Total:\s+2,", result), result
    if version == "10.1.1" and config == "Release":
        # This is the quick-start project. Keep its published example reproducible.
        [summary] = [line for line in result.splitlines() if line.startswith("droplet   lines ")]
        example = summary.replace(str(report), report.name)
        assert example in (ROOT / "README.md").read_text().splitlines(), example
    reference = read_xml(xml, HERE, "Rules")
    measured = read_xml(report, HERE, "Rules")
    compare(HERE, "Rules", reference, measured, xml.with_name("coverage.json"), detail)
    check_equal("staged input", original, binaries(suite.parent))
    print("Collector", version, config, measured.totals, flush=True)
    return measured


def guardrails(suite, work):
    report = work / "result.xml"
    args = [DROPLET, suite, "--output", report]
    for extra in (["--coverlet-version", "11", "--include", "Rules.dll"],
                  ["--branch-mode", "edge", "--settings", SETTINGS],
                  ["--branch-report", SETTINGS, "--settings", SETTINGS],
                  ["--output", SETTINGS, "--settings", SETTINGS],
                  ["--settings", SETTINGS, "--include", "ModernTests.dll"]):
        execute(*args, *extra, expected=2)
    settings = work / "invalid.runsettings"
    for text in ("<!DOCTYPE RunSettings><RunSettings/>", "<RunSettings/>",
                 SETTINGS.read_text().replace("<Include>", "<Unknown/><Include>"),
                 SETTINGS.read_text().replace("[Rules]*", "[bad"),
                 SETTINGS.read_text().replace("true", "invalid")):
        settings.write_text(text)
        execute(*args, "--settings", settings, expected=2)
    assert not report.exists()

    # Simulate a source tree rebased by a deterministic build. Include the
    # test assembly and leave the product with no matching types. A selected
    # empty assembly should contribute a package and zero lines.
    stage = work / "staged input"
    shutil.copytree(suite.parent, stage)
    relocated = work / "checkout"
    relocated.mkdir()
    shutil.copyfile(HERE / "Suite/ShippingTests.cs", relocated / "ShippingTests.cs")
    (stage / "CoverletSourceRootsMapping_ModernTests").write_text(
        f"Tests.csproj|{relocated}/={HERE}/Suite/\n", encoding="utf-16")
    settings.write_text(SETTINGS.read_text().replace("[Rules]*", "[Rules]Absent,[ModernTests]*")
                        .replace("<IncludeTestAssembly>false", "<IncludeTestAssembly>true"))
    execute(DROPLET, stage / suite.name, "--settings", settings, "--output", report,
            "--source-root", work)
    packages = {p.get("name"): p for p in ET.parse(report).findall("./packages/package")}
    assert set(packages) == {"Rules", "ModernTests"}, packages.keys()
    assert not packages["Rules"].findall("./classes/class")
    assert "checkout/ShippingTests.cs" in {
        c.get("filename") for c in packages["ModernTests"].findall("./classes/class")}

    # Simulate the runtime list from a .NET 10-only host under a spaced path.
    host = Path(shutil.which("dotnet")).resolve()
    listing = []
    (work / "shared frameworks").mkdir()
    for line in output(host, "--list-runtimes").splitlines():
        name, version, base = line.split(" ", 2)
        if not version.startswith("10.0."):
            continue
        folder = work / "shared frameworks" / name
        if not folder.exists():
            folder.symlink_to(base[1:-1], target_is_directory=True)
        listing.append(f"{name} {version} [{folder}]")
    fake = work / "dotnet"
    fake.write_text("#!/bin/sh\ncat <<'EOF'\n" + "\n".join(reversed(listing)) + "\nEOF\n")
    fake.chmod(0o755)
    env = dict(os.environ, PATH=str(work) + os.pathsep + os.environ["PATH"])
    execute(*args, "--settings", SETTINGS, "--include", "Rules.dll",
            "--", host, "vstest", "@target", "--TestCaseFilter:Category!=Slow", env=env)
    fake.write_text("#!/bin/sh\necho 'Microsoft.NETCore.App 8.0.34 [/absent]'\n")
    assert "expected .NET 10" in execute(*args, "--include", "Rules.dll", expected=2, env=env)


def main():
    os.chdir(HERE)
    configure()
    assert output("coverlet", "--version").startswith("10.1.1.")
    counts = {}
    variants = [("Release", version) for version in COVERLET_10]
    for config, version in [("Debug", "10.1.1"), *variants]:
        execute("dotnet", "build", "Suite", "-c", config, "-p:CollectorVersion=" + version)
        assets = json.loads((HERE / "Suite/obj/project.assets.json").read_text())
        assert "coverlet.collector/" + version in assets["libraries"]
        suite = HERE / f"Suite/bin/{config}/net10.0/ModernTests.dll"
        with tempfile.TemporaryDirectory() as tmp:
            work = Path(tmp)
            data = collector(suite, config, version, work)
            if config == "Release":
                counts[version] = data.totals
            if version == "10.1.1":
                stats, _, report = audit((HERE, suite, "Rules"), work / "console", binaries(suite.parent))
                assert stats["passed"] == 3 and report.totals[1] > data.totals[1]
                print("Console", version, config, report.totals, flush=True)
                if config == "Release":
                    # Fall-through to the NOP before a try must not count as a
                    # taken jump in a loop with an open-ended finally.
                    source = Path("Rules/Postage.cs")
                    branch = next(i for i, line in enumerate(source.read_text().splitlines(), 1)
                                  if "if (priority > 0)" in line)
                    check_equal("pre-try jump", (1, 2), report.conditions[(source.as_posix(), branch)])
                    guardrails(suite, work)
                    copy = work / "unreachable"
                    shutil.copytree(suite.parent, copy)
                    execute("dotnet", "run", "--project", "DeadCode", "--", copy / "Rules.dll")
                    stats, _, changed = audit((HERE, copy / suite.name, "Rules"),
                                              work / "dead-code", binaries(copy))
                    check_equal("unreachable JSON outcomes", 2, stats["unreachable"])
                    check_equal("unreachable excluded from totals", report.totals[3] - 2, changed.totals[3])
                    hits, valid = changed.totals[2:]
                    threshold = hits * 100 // valid
                    assert threshold > hits * 100 // (valid + 2)
                    gate = [DROPLET, copy / suite.name, "--include", "Rules.dll",
                            "--output", work / "gate.xml", "--min-branch"]
                    execute(*gate, str(threshold))
                    execute(*gate, str(threshold + 1), expected=3)
    # CompilerGenerated excludes the local function only before 10.1.1.
    assert counts["10.1.1"][1] > counts["10.1.0"][1]
    print(".NET 10 comparisons passed")


if __name__ == "__main__":
    main()

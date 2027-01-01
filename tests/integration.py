"""End-to-end checks against real portable PDBs, embedded PDBs and VSTest."""
from concurrent.futures import ThreadPoolExecutor
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
os.chdir(ROOT)
CLI = ROOT / "dist/droplet"


def run(*args, expected=0, cwd=ROOT, env=None):
    p = subprocess.run([CLI, *args], cwd=cwd, env=env, text=True,
                       stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=90)
    assert p.returncode == expected, (args, p.returncode, p.stdout)
    return p.stdout


def snapshot(folder):
    return {f: sha256(f.read_bytes()).digest() for f in folder.rglob("*") if f.is_file()}


def totals(report):
    doc = ET.parse(report).getroot()
    return tuple(int(doc.attrib[key]) for key in
                 ("lines-covered", "lines-valid", "branches-covered", "branches-valid"))


def exercise(config, work):
    subprocess.run(["dotnet", "build", "tests/Runner", "-c", config], check=True)
    folder = ROOT / f"tests/Runner/bin/{config}/net8.0"
    before = snapshot(folder)
    dll = folder / "Runner.dll"
    report = work / "nested folder" / "report.xml"
    options = [dll, "--include", "Ledger.dll", "--output", report]
    cmd = ["--", "dotnet", "@target"]
    detail = work / "branch details" / "report.json"
    output = run(*options, "--show-missing", "--branch-report", detail, *cmd)
    outcomes = json.loads(detail.read_text())
    assert len(outcomes) == 2 and sum(b["hit"] for b in outcomes) == 1
    assert {b["ordinal"] for b in outcomes} == {0, 1}
    assert {b["path"] for b in outcomes} == {0, 1}
    assert len({b["offset"] for b in outcomes}) == 1
    assert len({b["target"] for b in outcomes}) == 2
    assert all(b["module"] == "Ledger.dll" and b["file"] == "tests/Ledger/Quote.cs"
               and b["line"] == 7 and b["listed"] for b in outcomes)
    assert "missed lines: 8, 12" in output and "branches at: 7 (1/2 taken)" in output
    assert "droplet   prepare" not in output
    release = config == "Release"
    assert totals(report) == ((2, 4, 1, 2) if release else (4, 6, 1, 2))
    tree = ET.parse(report)
    assert tree.find(".//class").get("filename") == "tests/Ledger/Quote.cs"
    lines = {int(x.get("number")): int(x.get("hits")) for x in tree.findall(".//line")}
    assert lines == ({7: 1, 8: 0, 9: 1, 12: 0} if release else
                     {6: 1, 7: 1, 8: 0, 9: 1, 10: 1, 12: 0})
    timed = subprocess.run([CLI, *options, "--timings", "--min-line", "50",
                            "--min-branch", "50", *cmd], check=True, capture_output=True, text=True)
    assert "droplet   prepare" not in timed.stdout
    assert re.search(r"^droplet   prepare \d+ms   command \d+ms   report \d+ms$",
                     timed.stderr, flags=re.MULTILINE), timed.stderr
    run(*options, "--min-branch", "51", *cmd, expected=3)
    run(*options, "--min-line", "100", *cmd, "fail", expected=17)
    assert totals(report)[2:] == (1, 2)
    run(*options, "--min-branch", "100", *cmd, "negative")
    assert totals(report) == ((3, 4, 2, 2) if release else (5, 6, 2, 2))
    run(*options, "--include", "Flow.dll", "--branch-report", detail, *cmd, "flow")
    # Task.Yield() has two destinations in Coverlet. Direct mode skips the
    # compiler-generated await check and retains the seven switch outcomes.
    assert totals(report) == ((19, 21, 10, 11) if release else (29, 31, 10, 11))
    assert len(json.loads(detail.read_text())) == 11
    run(*options, "--include", "Flow.dll", "--branch-mode", "edge",
        "--branch-report", detail, *cmd, "flow")
    assert totals(report) == ((19, 21, 8, 9) if release else (29, 31, 8, 9))
    switch = [b for b in json.loads(detail.read_text()) if b["module"] == "Flow.dll"]
    assert sorted(b["path"] for b in switch) == list(range(7))
    assert all(b["hit"] for b in switch)
    tree = ET.parse(report)
    assert len(tree.findall(".//package")) == 2
    assert len(tree.findall(".//class")) == 3
    assert any(x.get("condition-coverage") == "100% (7/7)" for x in tree.findall(".//line"))
    assert snapshot(folder) == before

    if release:
        run(*options, "--", "true", "@target", expected=2)
        assert totals(report) == (0, 4, 0, 2)
        run(*options, "--", "dotnet", "Runner.dll", expected=2)
        run(*options, "--min-line", "-1", *cmd, expected=2)
        run(*options, "--min-branch", "101", *cmd, expected=2)
        run(*options, "--include", "../Ledger.dll", *cmd, expected=2)
        run(*options, "--branch-mode", "unknown", *cmd, expected=2)
        run(*options, "--branch-report", "", *cmd, expected=2)
        run(*options, "--branch-report", "Ledger.dll", *cmd, expected=2)
        run(*options, "--branch-report", report, *cmd, expected=2)
        run(*options, "--branch-report", "nested folder/../nested folder/report.xml",
            *cmd, cwd=work, expected=2)

        # Failure to publish cannot turn a failed test into a tool-specific exit status.
        blocked = work / "not-a-directory"
        blocked.write_text("unchanged")
        run(dll, "--include", "Ledger.dll", "--output", blocked / "report.xml",
            *cmd, "fail", expected=17)
        assert blocked.read_text() == "unchanged"

        # Both invocations must be free to stage the same input at once.
        def one(i):
            path = work / f"{i}.xml"
            run(dll, "--include", "Ledger.dll", "--output", path, *cmd,
                "negative" if i else "positive")
            return totals(path)
        with ThreadPoolExecutor(max_workers=2) as pool:
            assert list(pool.map(one, [0, 1])) == [(2, 4, 1, 2), (3, 4, 2, 2)]
        assert snapshot(folder) == before

        # A separate process contributes its hits to the same mapping.
        run(*options, "--", "sh", "-ec", 'dotnet "$1" & dotnet "$1" negative; wait',
            "parallel", "@target")
        assert totals(report) == (3, 4, 2, 2)
        copy = work / "input with spaces"
        shutil.copytree(folder, copy)
        run(copy / "Runner.dll", "--include", "Ledger.dll", *cmd, cwd=work)
        assert totals(work / "coverage.cobertura.xml") == (2, 4, 1, 2)
        # Staging must work on a read-only build. A nested dependency can
        # have the same name as a selected assembly. It must remain a copy.
        nested = copy / "resources"
        nested.mkdir()
        (nested / "Ledger.dll").write_text("unchanged")
        selected = [copy / "Ledger.dll", copy / "Ledger.pdb"]
        for file in selected:
            file.chmod(0o444)
        snapshot_before = snapshot(copy)
        run(copy / "Runner.dll", "--include", "Ledger.dll", "--output", report,
            "--", "sh", "-ec",
            'file="$(dirname "$1")/resources/Ledger.dll"; test "$(cat "$file")" = unchanged; '
            'echo modified > "$file"; dotnet "$1"', "stage", "@target")
        assert totals(report) == (2, 4, 1, 2)
        assert snapshot(copy) == snapshot_before
        for file in selected:
            file.chmod(0o644)
        (nested / "link").symlink_to(copy / "Ledger.dll")
        assert "Symlink" in run(copy / "Runner.dll", "--include", "Ledger.dll", *cmd, expected=2)
        (nested / "link").unlink()
        (copy / "link").symlink_to(copy / "Runner.dll")
        assert "Symlink" in run(copy / "Runner.dll", "--include", "Ledger.dll", *cmd, expected=2)
        (copy / "link").unlink()
        fake_host = work / "dotnet"
        fake_host.write_text("#!/bin/sh\necho 'Microsoft.NETCore.App 9.0.1 [/opt/runtime]'\n")
        fake_host.chmod(0o755)
        assert "expected .NET 8" in run(*options, *cmd, env={**os.environ, "PATH": str(work)}, expected=2)
        shutil.copyfile(ROOT / "tests/Runner/bin/Debug/net8.0/Ledger.pdb", copy / "Ledger.pdb")
        run(copy / "Runner.dll", "--include", "Ledger.dll", *cmd, expected=2)
        (copy / "Ledger.pdb").unlink()
        run(copy / "Runner.dll", "--include", "Ledger.dll", *cmd, expected=2)


with tempfile.TemporaryDirectory() as tmp:
    work = Path(tmp)
    assert "droplet" in run("--help")
    assert "0.4.0" in run("--version")
    run(expected=2)
    for config in ("Debug", "Release"):
        exercise(config, work)
    subprocess.run(["dotnet", "build", "tests/Suite", "-c", "Release"], check=True)
    run("tests/Suite/bin/Release/net8.0/Suite.dll", "--include", "Ledger.dll",
        "--output", work / "suite.xml")
    assert totals(work / "suite.xml") == (2, 4, 1, 2)

    # In a ?? b ?? c the final instruction is reachable from either jump.
    # Only the first jump is taken. Both destinations count in Coverlet.
    for mode, hits in (("coverlet", 2), ("edge", 1)):
        report = work / f"{mode}.xml"
        detail = work / f"{mode}.json"
        run("tests/Suite/bin/Release/net8.0/Suite.dll", "--include", "Decisions.dll",
            "--output", report, "--branch-mode", mode, "--branch-report", detail)
        branches = json.loads(detail.read_text())
        # Iterator dispatch must not hide the first user condition.
        assert sum(b["hit"] for b in branches if b["line"] == 29) == 2
        outcomes = [b for b in branches if b["line"] == 8]
        assert len(outcomes) == 4 and sum(b["hit"] for b in outcomes) == hits
        assert len({b["target"] for b in outcomes}) == 3
        # Two methods write to distinct instructions under one branch key.
        shared = [b for b in branches if b["line"] == 54]
        assert len(shared) == (2 if mode == "coverlet" else 4), shared
        assert sum(b["hit"] for b in shared) == 1
        # The switch ran, but the unselected arms must remain uncovered.
        lines = {int(x.get("number")): int(x.get("hits"))
                 for x in ET.parse(report).findall(".//line")}
        assert [lines[n] for n in (12, 13, 14, 15)] == [0, 0, 1, 0]
print("Droplet integration checks passed")

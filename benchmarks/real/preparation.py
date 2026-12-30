"""Measure standalone staging and IL rewriting with Droplet 0.2.0 and 0.3.0."""
import argparse
from collections import defaultdict
import csv
from io import BytesIO
from math import isfinite
from pathlib import Path
import re
import resource
from statistics import median
import struct
import subprocess
import tempfile
from time import perf_counter_ns

from run import DROPLET, HERE, PROJECTS, binaries, check_equal, output, prepare


def logical_map(data):
    """Remove only DRP3 storage metadata to compare with the DRP2 logical map."""
    stream = BytesIO(data)

    def word():
        return struct.unpack("<I", stream.read(4))[0]

    check_equal("map version", b"DRP3", stream.read(4))
    for _ in range(2 * word()):
        stream.read(word())
    logical = bytearray(b"DRP2" + data[4:stream.tell()])
    slots, points, aliases = word(), word(), word()
    used = set()
    for _ in range(points):
        used.add(word())
        record = stream.read(13)
        logical.extend(record)
        if record[-1]:
            logical.extend(stream.read(17))
    for _ in range(aliases):
        if word() >= points:
            raise ValueError("Invalid probe alias")
        used.add(word())
    check_equal("trailing bytes", b"", stream.read())
    check_equal("allocated slots", set(range(slots)), used)
    return logical, slots, points, aliases


def cpu():
    usage = resource.getrusage(resource.RUSAGE_CHILDREN)
    return (usage.ru_utime + usage.ru_stime) * 1000


def measure(inputs, previous):
    repo, dll, module = inputs
    with tempfile.TemporaryDirectory() as folder:
        root = Path(folder)
        before = cpu()
        start = perf_counter_ns()
        if previous:
            cmd = ["dotnet", previous.parent / "Droplet.IL.dll", root, dll, "coverlet"]
        else:
            # Include the framework discovery performed by the 0.3.0 CLI.
            listing = output("dotnet", "--list-runtimes", cwd=repo)
            version, base = re.findall(r"^Microsoft\.NETCore\.App (8\.0\.\S+) \[(.*)\]$", listing, re.M)[-1]
            cmd = [DROPLET.parent / "droplet-il", root, dll, "coverlet", Path(base) / version]
        subprocess.run([*cmd, module + ".dll"], cwd=repo, check=True)
        elapsed = (perf_counter_ns() - start) / 1e6
        spent = cpu() - before
        # All validation and cleanup is outside the timer.
        return elapsed, spent, (root / "map").read_bytes(), (root / "hits").stat().st_size


def collect(args):
    baseline = args.baseline.resolve()
    check_equal("baseline", "droplet 0.2.0", output(baseline, "--version"))
    check_equal("current CLI", "droplet 0.3.0", output(DROPLET, "--version"))
    with args.out.open("x", newline="") as stream:
        writer = csv.writer(stream, lineterminator="\n")
        writer.writerow(["project", "round", "first", "previous_ms", "droplet_ms",
                         "previous_cpu_ms", "droplet_cpu_ms", "points", "aliases", "slots"])
        for name in args.only or PROJECTS:
            inputs = prepare(args.work.resolve(), name, True)
            original = binaries(inputs[1].parent)
            print(f"{name} · {args.rounds} preparation pairs", flush=True)
            for i in range(args.rounds):
                order = ["previous", "droplet"] if i % 2 == 0 else ["droplet", "previous"]
                pair = {t: measure(inputs, baseline if t == "previous" else None) for t in order}
                old, old_cpu, old_map, old_size = pair["previous"]
                new, new_cpu, new_map, new_size = pair["droplet"]
                logical, slots, points, aliases = logical_map(new_map)
                if old_map != logical:
                    raise ValueError(f"{name} logical map changed")
                check_equal("hit file sizes", (points, slots), (old_size, new_size))
                writer.writerow([name, i + 1, order[0], f"{old:.3f}", f"{new:.3f}",
                                 f"{old_cpu:.3f}", f"{new_cpu:.3f}", points, aliases, slots])
            check_equal(f"{name} input changes", original, binaries(inputs[1].parent))
            stream.flush()


def summarize(path):
    projects = defaultdict(list)
    with path.open(newline="") as stream:
        for record in csv.DictReader(stream):
            projects[record["project"]].append(record)
    print("| Project | Stores in 0.2.0 | Stores in 0.3.0 | 0.2.0 | 0.3.0 | Change | CPU before → after |")
    print("| --- | ---: | ---: | ---: | ---: | ---: | ---: |")
    for name, rows in projects.items():
        counts = set()
        for i, row in enumerate(rows):
            check_equal("round", (i + 1, "droplet" if i % 2 else "previous"),
                        (int(row["round"]), row["first"]))
            counts.add((int(row["points"]) + int(row["aliases"]), int(row["slots"])))
        [(before, after)] = counts
        times = [[float(r[key]) for r in rows] for key in
                 ("previous_ms", "droplet_ms", "previous_cpu_ms", "droplet_cpu_ms")]
        if not all(isfinite(t) and t > 0 for col in times for t in col):
            raise ValueError(f"Bad timing for {name}")
        old, new, cpu_old, cpu_new = map(median, times)
        print(f"| {name} | {before:,} | {after:,} | {old:,.0f} ms | {new:,.0f} ms "
              f"| {new / old - 1:+.1%} | {cpu_old:,.0f} → {cpu_new:,.0f} ms |")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--baseline", type=Path, help="path to the 0.2.0 CLI")
    parser.add_argument("--work", type=Path, help="pinned builds already made by run.py")
    parser.add_argument("--out", type=Path, help="new CSV to create")
    parser.add_argument("--only", action="append", choices=PROJECTS)
    parser.add_argument("--rounds", type=int, default=24)
    args = parser.parse_args()
    if args.baseline or args.work or args.out or args.only:
        if not (args.baseline and args.work and args.out and args.rounds > 0):
            parser.error("use --baseline, --work and --out together, with positive --rounds")
        collect(args)
    summarize(args.out or (HERE / "preparation.csv"))

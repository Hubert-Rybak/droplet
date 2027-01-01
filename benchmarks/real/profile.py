"""Sample the published Native AOT adapter while it prepares an upstream suite."""
import argparse
from bisect import bisect_right
from collections import Counter
import csv
import os
from pathlib import Path
import re
import struct
import subprocess
import tempfile

from run import DROPLET, binaries, check_equal, output, prepare

# Count a stack once per matching operation. These are inclusive counts.
OPERATIONS = {
    "Copy files": "System_IO_FileSystem__CopyFile",
    "Plan methods": "Droplet_IL_MemberSelection__Plan",
    "Find branches": "Droplet_IL_Branches__Find",
    "Rewrite IL": "__g__Rewrite_",
    "Write module": "Mono_Cecil_ModuleDefinition__Write_0",
    "Write map": "Droplet_IL_ProbeMap__Write",
}


def symbols(debug):
    result = []
    for line in output("nm", "-n", "--defined-only", debug).splitlines():
        bits = line.split(maxsplit=2)
        if len(bits) == 3 and bits[1] in "tTwW":
            result.append((int(bits[0], 16), bits[2]))
    addresses, names = zip(*result)
    for symbol in OPERATIONS.values():
        if not any(symbol in name for name in names):
            raise ValueError(f"{symbol} missing in debug symbols")
    return addresses, names


def counts(path, addresses, names):
    # gperftools CPU profiles contain little-endian 64-bit counts, stack PCs
    # and a copy of the memory mappings on Linux x64. Each process randomizes
    # the load address, so resolve its frames before combining the samples.
    data = path.read_bytes()
    region = re.search(rb"^([0-9a-f]+)-([0-9a-f]+) r-xp ([0-9a-f]+) .*?/Droplet\.IL$", data, re.M)
    if not region or struct.unpack_from("<5Q", data) != (0, 3, 0, 1000, 0):
        raise ValueError(f"Expected a 1000 Hz Linux x64 gperftools CPU profile in {path}")
    start, end, offset = (int(value, 16) for value in region.groups())
    result = Counter()
    pos = 40
    while True:
        count, depth = struct.unpack_from("<QQ", data, pos)
        pos += 16
        if not count:
            if depth != 1 or struct.unpack_from("<Q", data, pos)[0] or not result["samples"]:
                raise ValueError(f"Missing samples or invalid trailer in {path}")
            return result
        if not 0 < depth <= 1024:
            raise ValueError(f"Invalid stack depth in {path}")
        frames = set()
        for i in range(depth):
            pc = struct.unpack_from("<Q", data, pos)[0]
            pos += 8
            if i:
                pc -= 1  # Resolve return addresses at the call site.
            if start <= pc < end:
                index = bisect_right(addresses, pc - start + offset) - 1
                if index >= 0:
                    frames.add(names[index])
        result["samples"] += count
        for key, symbol in OPERATIONS.items():
            if any(symbol in frame for frame in frames):
                result[key] += count


def collect(args):
    build = DROPLET.parents[1] / "adapter/bin/Release/net10.0/linux-x64/publish"
    exe = build / "Droplet.IL"
    if exe.read_bytes() != DROPLET.with_name("droplet-il").read_bytes():
        raise ValueError("Rebuild before profiling. The installed and published adapters differ.")
    table = symbols(build / "Droplet.IL.dbg")
    runtimes = output("dotnet", "--list-runtimes")
    with args.out.open("x", newline="") as stream:
        writer = csv.writer(stream, lineterminator="\n")
        writer.writerow(["project", "run", "samples", *OPERATIONS])
        for project in ("AutoMapper", "MediatR"):
            _, dll, module = prepare(args.work.resolve(), project, True, "net10.0")
            original = binaries(dll.parent)
            for run in range(1, args.runs + 1):
                with tempfile.TemporaryDirectory() as tmp:
                    profile = Path(tmp) / "cpu.prof"
                    env = dict(os.environ, LD_PRELOAD=args.profiler, CPUPROFILE=str(profile),
                               CPUPROFILE_FREQUENCY="1000")
                    subprocess.run([exe, tmp, dll, "coverlet", runtimes, "", "", module + ".dll"],
                                   check=True, env=env)
                    check_equal("unchanged build", original, binaries(dll.parent))
                    result = counts(profile, *table)
                    writer.writerow([project, run, result["samples"], *(result[k] for k in OPERATIONS)])


def summary(path):
    projects = {}
    with path.open(newline="") as stream:
        for row in csv.DictReader(stream):
            total = projects.setdefault(row["project"], Counter())
            for key in ["samples", *OPERATIONS]:
                number = int(row[key])
                if not 0 <= number <= int(row["samples"]):
                    raise ValueError(f"Invalid sample count in {row}")
                total[key] += number
    print("| Project | Samples | " + " | ".join(OPERATIONS) + " |")
    print("| --- | ---: |" + " ---: |" * len(OPERATIONS))
    for name, result in projects.items():
        n = result["samples"]
        print(f"| {name} | {n:,} | " + " | ".join(f"{result[k]/n:.1%}" for k in OPERATIONS) + " |")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, default=Path(__file__).with_name("profile.csv"))
    parser.add_argument("--work", type=Path, help="sample existing .NET 10 builds from run.py")
    parser.add_argument("--profiler", default="libprofiler.so.0", help="path to gperftools libprofiler")
    parser.add_argument("--runs", type=int, default=24)
    args = parser.parse_args()
    if args.work:
        if args.runs <= 0:
            parser.error("--runs must be positive")
        collect(args)
    summary(args.out)

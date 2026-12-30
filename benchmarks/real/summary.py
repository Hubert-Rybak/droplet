"""Reproduce the README medians and check the recorded run order."""
import argparse
import csv
import json
from math import isfinite
from pathlib import Path
from statistics import median, quantiles

from run import HERE, ORDERS, PROJECTS, TOOLS, check_equal


def ratio(pair):
    return f"{pair[0]:,}/{pair[1]:,}"


def spread(values):
    q1, _, q3 = quantiles(values, n=4, method="inclusive")
    return f"{q1:.2f}–{q3:.2f} s"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", nargs="?", type=Path, default=HERE)
    parser.add_argument("--spread", action="store_true", help="show quartiles and paired results")
    parser.add_argument("--check", action="store_true", help="compare coverage against published audit.json")
    args = parser.parse_args()
    audit = json.loads((args.directory / "audit.json").read_text())
    projects = audit["projects"]
    rounds = audit["rounds"]
    if args.check:
        expected = json.loads((HERE / "audit.json").read_text())["projects"]
        for name, result in projects.items():
            for field in ("commit", "passed", "skipped", "files", "lines", "branches", "lines_sha256",
                          "branches_sha256", "xml_outcomes", "xml_conditions_sha256"):
                check_equal(f"{name} {field}", expected[name][field], result[field])
    if not rounds:
        print(f"Coverage verified for {len(projects)} projects.")
        return
    with (args.directory / "results.csv").open(newline="") as stream:
        samples = list(csv.DictReader(stream))
    check_equal("sample count", len(projects) * rounds * len(TOOLS), len(samples))
    rows = iter(samples)
    if args.spread:
        print("| Project | Plain IQR | Droplet IQR | Coverlet IQR | Paired change | Droplet quicker |")
        print("| --- | ---: | ---: | ---: | ---: | ---: |")
    else:
        print("| Project | Passed | Lines | Branches | Plain | Droplet | Coverlet | Time vs Coverlet |")
        print("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |")
    for name, result in projects.items():
        spec = PROJECTS[name]
        check_equal(name, spec["commit"], result["commit"])
        project = f"[{name}](https://github.com/{spec['repo']}/tree/{spec['commit']})"
        times = {key: [] for key in TOOLS}
        for i in range(rounds):
            for pos, tool in enumerate(ORDERS[i % len(ORDERS)], 1):
                row = next(rows)
                check_equal("run order", (name, i + 1, pos, tool),
                            (row["project"], int(row["round"]), int(row["position"]), row["tool"]))
                seconds = float(row["milliseconds"]) / 1000
                if not isfinite(seconds) or seconds <= 0:
                    raise ValueError(f"Bad time in {row}")
                times[tool].append(seconds)
        if args.spread:
            changes = [d / c - 1 for d, c in zip(times["droplet"], times["coverlet"])]
            wins = sum(delta < 0 for delta in changes)
            print(f"| {project} | " + " | ".join(spread(times[t]) for t in TOOLS)
                  + f" | {median(changes):+.1%} | {wins}/{rounds} |")
        else:
            plain, droplet, coverlet = (median(times[t]) for t in TOOLS)
            print(f"| {project} | {result['passed']:,} | {ratio(result['lines'])} | "
                  f"{ratio(result['branches'])} | {plain:.2f} s | {droplet:.2f} s | "
                  f"{coverlet:.2f} s | {droplet / coverlet - 1:+.1%} |")


if __name__ == "__main__":
    main()

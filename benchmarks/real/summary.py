"""Reproduce the README medians and check the recorded run order."""
import argparse
import csv
import json
from itertools import permutations
from math import isfinite
from pathlib import Path
from statistics import median, quantiles

from run import HERE, PROJECTS, TOOLS, check_equal, orders


def ratio(pair):
    return f"{pair[0]:,}/{pair[1]:,}"


def spread(values):
    if len(values) == 1:
        return "—"
    q1, _, q3 = quantiles(values, n=4, method="inclusive")
    return f"{q1:.2f}–{q3:.2f} s"


def paired(times, reference):
    changes = [d / c - 1 for d, c in zip(times["droplet"], times[reference])]
    wins = sum(delta < 0 for delta in changes)
    change = median(changes)
    value = f"{change:+.2%}" if abs(change) < 0.0005 else f"{change:+.1%}"
    return f"{value} ({wins}/{len(changes)})"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", nargs="?", type=Path, default=HERE)
    tables = parser.add_mutually_exclusive_group()
    tables.add_argument("--spread", action="store_true", help="show quartiles and paired results")
    tables.add_argument("--compact", action="store_true", help="print the main README table")
    parser.add_argument("--check", action="store_true", help="compare coverage against published audit.json")
    args = parser.parse_args()
    audit = json.loads((args.directory / "audit.json").read_text())
    projects = audit["projects"]
    rounds = audit["rounds"]
    if args.check:
        expected = json.loads((HERE / "audit.json").read_text())["projects"]
        for name, result in projects.items():
            for field in ("commit", "passed", "skipped", "files", "lines", "branches", "lines_sha256",
                          "branches_sha256", "xml_outcomes", "xml_conditions_sha256", "test_cases_sha256"):
                check_equal(f"{name} {field}", expected[name][field], result[field])
    if not rounds:
        print(f"Coverage verified for {len(projects)} projects.")
        return
    with (args.directory / "results.csv").open(newline="") as stream:
        samples = list(csv.DictReader(stream))
    versions = audit["versions"]
    baseline = "previous" in versions
    tools = (*TOOLS, "previous") if baseline else TOOLS
    # The 0.2.0 data used lexicographic permutations.
    schedule = list(orders(tools) if audit.get("order") == "balanced" else permutations(tools))
    check_equal("sample count", len(projects) * rounds * len(tools), len(samples))
    rows = iter(samples)
    columns = ["plain", "previous", "droplet", "coverlet"] if baseline else list(TOOLS)
    if args.compact:
        columns.remove("plain")
    refs = ["previous", "coverlet"] if baseline else ["coverlet"]
    names = {"plain": "Plain", "droplet": "Droplet", "coverlet": "Coverlet"}
    if baseline:
        names.update(previous=versions["previous"].split()[-1], droplet=versions["droplet"].split()[-1])
    headers = ["Project"]
    if not args.spread:
        if not args.compact:
            headers.append("Passed")
        headers += ["Lines", "Branches"]
    headers += [names[t] + (" IQR" if args.spread else "") for t in columns]
    headers += [("Paired vs " if args.spread else "vs ") + names[t] for t in refs]
    print("| " + " | ".join(headers) + " |")
    print("| --- |" + " ---: |" * (len(headers) - 1))
    for name, result in projects.items():
        spec = PROJECTS[name]
        check_equal(name, spec["commit"], result["commit"])
        project = f"[{name}](https://github.com/{spec['repo']}/tree/{spec['commit']})"
        times = {key: [] for key in tools}
        for i in range(rounds):
            for pos, tool in enumerate(schedule[i % len(schedule)], 1):
                row = next(rows)
                check_equal("run order", (name, i + 1, pos, tool),
                            (row["project"], int(row["round"]), int(row["position"]), row["tool"]))
                seconds = float(row["milliseconds"]) / 1000
                if not isfinite(seconds) or seconds <= 0:
                    raise ValueError(f"Bad time in {row}")
                times[tool].append(seconds)
        fields = [project]
        if args.spread:
            fields += [spread(times[t]) for t in columns]
            fields += [paired(times, ref) for ref in refs]
        else:
            if not args.compact:
                fields.append(f"{result['passed']:,}")
            fields += [ratio(result["lines"]), ratio(result["branches"])]
            fields += [f"{median(times[t]):.2f} s" for t in columns]
            fields += [f"{median(times['droplet']) / median(times[t]) - 1:+.1%}" for t in refs]
        print("| " + " | ".join(fields) + " |")


if __name__ == "__main__":
    main()

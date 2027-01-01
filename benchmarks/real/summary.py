"""Reproduce the README medians and check the recorded run order."""
import argparse
import csv
import json
from math import isfinite
from pathlib import Path
from statistics import median, quantiles

from run import COVERLET_10, HERE, PROJECTS, SDK, TOOLS, check_equal, orders, revision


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


def audit_path(framework, release):
    if (framework, release) == ("net10.0", "10.1.1"):
        return Path("audit.json")
    if (framework, release) == ("net8.0", "6.0.4"):
        return Path("net8/audit.json")
    return Path(f"compatibility/{framework.removesuffix('.0')}-coverlet{release}.json")


def matrix(directory):
    """Check that the reference changes between rows, but inputs stay fixed."""
    print("| Target | Coverlet | Passed / skipped | Lines | Branches |")
    print("| --- | --- | ---: | ---: | ---: |")
    for framework in ("net10.0", "net8.0"):
        baseline = None
        releases = list(reversed(COVERLET_10))
        if framework == "net8.0":
            releases.append("6.0.4")
        for release in releases:
            path = audit_path(framework, release)
            data = json.loads((directory / path).read_text())
            versions = data["versions"]
            check_equal("framework", framework, versions["framework"])
            check_equal("SDK", SDK[framework], versions["dotnet_sdk"])
            check_equal("Coverlet", release, ".".join(versions["coverlet"].split(".")[:3]))
            projects = data["projects"]
            check_equal("suites", list(PROJECTS), list(projects))
            inputs = {"droplet": versions["droplet"], "runtimes": versions["dotnet_runtimes"]}
            for name, result in projects.items():
                check_equal(name, revision(PROJECTS[name], framework), result["commit"])
                inputs[name] = tuple(result[k] for k in ("commit", "module_dll_sha256", "test_dll_sha256",
                                                         "test_cases_sha256", "passed", "skipped"))
            if baseline is None:
                baseline = inputs
            check_equal(f"{framework} {release} inputs", baseline, inputs)

            def totals(key):
                return ratio([sum(p[key][i] for p in projects.values()) for i in range(2)])

            passed = sum(p["passed"] for p in projects.values())
            skipped = sum(p["skipped"] for p in projects.values())
            print(f"| {framework} | [{release}]({path}) | {passed:,} / {skipped} | "
                  f"{totals('lines')} | {totals('branches')} |")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", nargs="?", type=Path, default=HERE)
    tables = parser.add_mutually_exclusive_group()
    tables.add_argument("--matrix", action="store_true", help="verify the compatibility matrix and print totals")
    tables.add_argument("--spread", action="store_true", help="show quartiles and paired results")
    tables.add_argument("--compact", action="store_true", help="print the main README table")
    tables.add_argument("--phases", action="store_true", help="show medians of Droplet timing counters")
    parser.add_argument("--check", action="store_true", help="compare with the matching published coverage audit")
    args = parser.parse_args()
    if args.matrix:
        return matrix(args.directory)
    audit = json.loads((args.directory / "audit.json").read_text())
    projects = audit["projects"]
    rounds = audit["rounds"]
    versions = audit["versions"]
    framework = versions["framework"]
    for name, result in projects.items():
        check_equal(name, revision(PROJECTS[name], framework), result["commit"])
    if args.check:
        release = ".".join(versions["coverlet"].split(".")[:3])
        source = audit_path(framework, release)
        expected = json.loads((HERE / source).read_text())["projects"]
        for name, result in projects.items():
            for field in ("commit", "passed", "skipped", "files", "lines", "branches", "lines_sha256",
                          "branches_sha256", "unreachable", "xml_outcomes", "xml_conditions_sha256", "test_cases_sha256"):
                check_equal(f"{name} {field}", expected[name][field], result[field])
    if not rounds:
        print(f"Coverage verified for {len(projects)} projects.")
        return
    with (args.directory / "results.csv").open(newline="") as stream:
        samples = list(csv.DictReader(stream))
    tools = TOOLS
    check_equal("order", "balanced", audit["order"])
    schedule = list(orders(tools))
    check_equal("sample count", len(projects) * rounds * len(tools), len(samples))
    rows = iter(samples)
    columns = list(TOOLS)
    if args.compact:
        columns.remove("plain")
    names = {"plain": "Plain", "droplet": "Droplet", "coverlet": "Coverlet"}
    headers = ["Project"]
    if not args.spread:
        if not args.compact:
            headers.append("Passed")
        headers += ["Lines", "Branches"]
    headers += [names[t] + (" IQR" if args.spread else "") for t in columns]
    headers += ["Paired vs Coverlet" if args.spread else "vs Coverlet"]
    phases = ("prepare_ms", "command_ms", "report_ms")
    if args.phases:
        headers = ["Project", "Prepare", "Command", "Report"]
    print("| " + " | ".join(headers) + " |")
    print("| --- |" + " ---: |" * (len(headers) - 1))
    for name, result in projects.items():
        spec = PROJECTS[name]
        project = f"[{name}](https://github.com/{spec['repo']}/tree/{result['commit']})"
        times = {key: [] for key in tools}
        counters = {key: [] for key in phases}
        for i in range(rounds):
            for pos, tool in enumerate(schedule[i % len(schedule)], 1):
                row = next(rows)
                check_equal("run order", (name, i + 1, pos, tool),
                            (row["project"], int(row["round"]), int(row["position"]), row["tool"]))
                seconds = float(row["milliseconds"]) / 1000
                if not isfinite(seconds) or seconds <= 0:
                    raise ValueError(f"Bad time in {row}")
                times[tool].append(seconds)
                if tool == "droplet":
                    values = [int(row[k]) for k in phases]
                    if min(values) < 0 or sum(values) > seconds * 1000:
                        raise ValueError(f"Bad phases in {row}")
                    for key, value in zip(phases, values):
                        counters[key].append(value)
        fields = [project]
        if args.phases:
            fields += [f"{median(counters[key]):,.1f} ms" for key in phases]
        elif args.spread:
            fields += [spread(times[t]) for t in columns]
            fields.append(paired(times, "coverlet"))
        else:
            if not args.compact:
                fields.append(f"{result['passed']:,}")
            fields += [ratio(result["lines"]), ratio(result["branches"])]
            fields += [f"{median(times[t]):.2f} s" for t in columns]
            fields.append(f"{median(times['droplet']) / median(times['coverlet']) - 1:+.1%}")
        print("| " + " | ".join(fields) + " |")


if __name__ == "__main__":
    main()

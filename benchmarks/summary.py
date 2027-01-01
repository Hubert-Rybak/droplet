"""Recompute the Markdown table from run.py output on stdin."""
from collections import defaultdict
import csv
from math import isfinite
from statistics import median
import sys

samples = defaultdict(lambda: defaultdict(list))
for row in csv.DictReader(sys.stdin):
    times = samples[row["workload"]][row["tool"]]
    value = float(row["milliseconds"])
    if int(row["round"]) != len(times) + 1 or not isfinite(value) or value <= 0:
        raise ValueError(f"Bad sample in {row}")
    times.append(value)

if list(samples) != ["startup", "20M calls", "1000 methods", "xUnit"]:
    raise ValueError("Expected the four workloads from run.py")
for workload, tools in samples.items():
    if set(tools) != {"plain", "droplet", "coverlet"}:
        raise ValueError(f"Missing tool in {workload}")
if len({len(v) for group in samples.values() for v in group.values()}) != 1:
    raise ValueError("Workloads must have the same number of samples")

print("| Workload | Plain | Droplet | Coverlet | Time saved vs Coverlet |")
print("| --- | ---: | ---: | ---: | ---: |")
for workload, tools in samples.items():
    plain, droplet, coverlet = (median(tools[k]) for k in ("plain", "droplet", "coverlet"))
    print(f"| {workload} | {plain:,.1f} ms | {droplet:,.1f} ms | {coverlet:,.1f} ms "
          f"| {1 - droplet / coverlet:.1%} |")

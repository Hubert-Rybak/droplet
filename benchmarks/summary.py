"""Recompute the Markdown table from run.py output on stdin."""
from collections import defaultdict
import csv
from statistics import median
import sys

samples = defaultdict(lambda: defaultdict(list))
for row in csv.DictReader(sys.stdin):
    samples[row["workload"]][row["tool"]].append(float(row["milliseconds"]))

print("| Workload | Plain | Droplet | Coverlet | Time saved vs Coverlet |")
print("| --- | ---: | ---: | ---: | ---: |")
for workload, tools in samples.items():
    plain, droplet, coverlet = (median(tools[k]) for k in ("plain", "droplet", "coverlet"))
    print(f"| {workload} | {plain:,.1f} ms | {droplet:,.1f} ms | {coverlet:,.1f} ms "
          f"| {1 - droplet / coverlet:.1%} |")

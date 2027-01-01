"""Render every recorded sample as static SVG with no plotting dependencies."""
import csv
from html import escape
import json
from math import ceil
from pathlib import Path
from statistics import median
import sys

TOOLS = [("plain", "Plain VSTest", "#bac6d8"),
         ("droplet", "Droplet", "#ff7179"), ("coverlet", "Coverlet", "#5fd3c4")]
TICK = "#96a6bd"
PAPER = "#101620"
TEXT = "#f3f5f8"
LEFT, RIGHT = 405, 990


def label(x, y, value, size=17, color=TEXT, weight=400, align="start"):
    print(f'<text x="{x}" y="{y}" text-anchor="{align}" fill="{color}" '
          f'font-size="{size}" font-weight="{weight}">{escape(value)}</text>')


def rule(x, top, end, bottom, color, width=1):
    print(f'<path d="M{x} {top}L{end} {bottom}" stroke="{color}" stroke-width="{width}"/>')


def dots(values, limit, center, color):
    # Stack nearby observations without changing the horizontal time coordinate.
    lanes = (0, -7, 7, -14, 14)
    last = {lane: 0 for lane in lanes}
    for sec in sorted(values):
        x = LEFT + (RIGHT - LEFT) * sec / limit
        lane = next((dy for dy in lanes if x - last[dy] >= 7), min(last, key=last.get))
        last[lane] = x
        print(f'<circle cx="{x:.2f}" cy="{center + lane}" r="3.9" fill="{color}" '
              f'stroke="{PAPER}" stroke-width="1"><title>{sec:.3f} s</title></circle>')
    x = round(LEFT + (RIGHT - LEFT) * median(values) / limit, 2)
    rule(x, center - 16, x, center + 16, PAPER, 5)
    rule(x, center - 16, x, center + 16, TEXT, 2.5)


def chart(samples, versions):
    tools = [(key, title, color) for key, title, color in TOOLS
             if any(key in runs for runs in samples.values())]
    stride = 48 + 39 * len(tools)
    width, height = 1180, 124 + stride * len(samples)
    print(f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" '
          f'viewBox="0 0 {width} {height}" role="img" aria-labelledby="title description">')
    print('<title id="title">Elapsed time for each test run</title>')
    print('<desc id="description">Each dot is one test run. The vertical ticks mark medians. '
          'Each project has its own time scale in seconds. Lower values are faster.</desc>')
    print(f'<rect width="100%" height="100%" rx="18" fill="{PAPER}"/>')
    print('<g font-family="DejaVu Sans, sans-serif">')
    label(32, 46, "Elapsed time per run", 27, weight=700)
    label(32, 79, "One dot per run. Vertical marks show medians. Each suite has its own scale.", 18, "#b8c5d6")
    label(1146, 79, "Median", 18, "#b8c5d6", 700, "end")
    for group, (name, runs) in enumerate(samples.items()):
        y = 104 + group * stride
        seconds = max(max(t) for t in runs.values())
        limit = 2 * ceil(seconds / 2)
        rule(32, y, 1146, y, "#2a3340")
        label(32, y + 18 + stride // 2, name, 20, weight=700)
        for j in range(5):
            x = LEFT + (RIGHT - LEFT) * j / 4
            rule(x, y + 35, x, y + stride - 13, "#2d3948")
            label(x, y + 25, f"{limit * j / 4:g} s", 16, TICK, align="middle")
        for i, (tool, title, color) in enumerate(tools):
            cy = y + 55 + i * 39
            values = runs[tool]
            if tool == "droplet" and tool in versions:
                title = versions[tool].capitalize()
            elif tool == "coverlet" and tool in versions:
                title = "Coverlet " + ".".join(versions[tool].split(".")[:3])
            label(236, cy + 6, title, 18, color, 700)
            label(1146, cy + 6, f"{median(values):.2f} s", 19, TEXT, 700, "end")
            rule(LEFT, cy, RIGHT, cy, "#263240")
            dots(values, limit, cy, color)
    print("</g>\n</svg>")


if __name__ == "__main__":
    path = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).with_name("results.csv")
    samples = {}
    with path.open(newline="") as stream:
        for row in csv.DictReader(stream):
            runs = samples.setdefault(row["project"], {})
            runs.setdefault(row["tool"], []).append(float(row["milliseconds"]) / 1000)
    audit = path.with_name("audit.json")
    versions = json.loads(audit.read_text())["versions"] if audit.exists() else {}
    chart(samples, versions)

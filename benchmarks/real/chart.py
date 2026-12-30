"""Render every recorded sample as static SVG with no plotting dependencies."""
import csv
from html import escape
from math import ceil
from pathlib import Path
from statistics import median
import sys

TOOLS = [("plain", "Plain", "#a9b5c5"), ("droplet", "Droplet", "#ff686e"),
         ("coverlet", "Coverlet", "#5fd3c4")]
TICK = "#8492a6"
PAPER = "#101620"
TEXT = "#f3f5f8"


def label(x, y, value, size=17, color=TEXT, weight=400, align="start"):
    print(f'<text x="{x}" y="{y}" text-anchor="{align}" fill="{color}" '
          f'font-size="{size}" font-weight="{weight}">{escape(value)}</text>')


def rule(x, top, end, bottom, color, width=1):
    print(f'<path d="M{x} {top}L{end} {bottom}" stroke="{color}" stroke-width="{width}"/>')


def chart(samples):
    width, height = 1080, 124 + 144 * len(samples)
    print(f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" '
          f'viewBox="0 0 {width} {height}" role="img" aria-labelledby="title description">')
    print('<title id="title">Elapsed time for each test run</title>')
    print('<desc id="description">Each dot is one test run. The vertical ticks mark medians. '
          'Each project has its own time scale in seconds. Lower values are faster.</desc>')
    print(f'<rect width="100%" height="100%" rx="18" fill="{PAPER}"/>')
    print('<g font-family="DejaVu Sans, sans-serif">')
    label(32, 46, "Elapsed time per run", 27, weight=700)
    label(32, 79, "One dot per run. Vertical marks show medians. Each suite has its own scale.", 17, "#b8c5d6")
    label(1044, 79, "Median", 17, "#b8c5d6", 700, "end")
    for group, (name, runs) in enumerate(samples.items()):
        y = 104 + group * 144
        seconds = max(max(t) for t in runs.values())
        limit = 2 * ceil(seconds / 2)
        rule(32, y, 1044, y, "#2a3340")
        label(32, y + 88, name, 19, weight=700)
        for j in range(5):
            x = 340 + 141 * j
            rule(x, y + 35, x, y + 130, "#2d3948")
            label(x, y + 25, f"{limit * j / 4:g} s", 15, TICK, align="middle")
        for i, (tool, title, color) in enumerate(TOOLS):
            cy = y + 49 + i * 33
            values = runs[tool]
            center = median(values)
            label(225, cy + 6, title, 17, color, 700)
            label(1044, cy + 6, f"{center:.2f} s", 18, TEXT, 700, "end")
            rule(340, cy, 904, cy, "#263240")
            for n, value in enumerate(values):
                x = 340 + 564 * value / limit
                dy = (0, -5, 5)[n % 3]
                print(f'<circle cx="{x:.2f}" cy="{cy + dy}" r="4.6" fill="{color}" '
                      f'stroke="{PAPER}" stroke-width="1" opacity=".92"/>')
            x = round(340 + 564 * center / limit, 2)
            rule(x, cy - 12, x, cy + 12, PAPER, 6)
            rule(x, cy - 12, x, cy + 12, TEXT, 2.5)
    print("</g>\n</svg>")


if __name__ == "__main__":
    path = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).with_name("results.csv")
    samples = {}
    with path.open(newline="") as stream:
        for row in csv.DictReader(stream):
            tools = samples.setdefault(row["project"], {name: [] for name, _, _ in TOOLS})
            tools[row["tool"]].append(float(row["milliseconds"]) / 1000)
    chart(samples)

"""Normalize coverage without discarding files, lines or individual outcomes."""
from collections import Counter
from dataclasses import dataclass
from hashlib import sha256
import json
from math import isclose
from pathlib import Path
import re
from xml.etree import ElementTree as ET


def check_equal(label, expected, actual):
    if expected == actual:
        return
    if isinstance(expected, dict) and isinstance(actual, dict):
        keys = sorted(set(expected) | set(actual))
        diffs = [f"{k}: {expected.get(k)!r} != {actual.get(k)!r}"
                 for k in keys if expected.get(k) != actual.get(k)]
        raise ValueError(f"{label}: {len(diffs)} mismatches\n" + "\n".join(diffs[:15]))
    raise ValueError(f"{label}: {expected!r} != {actual!r}")


def digest(mapping):
    data = json.dumps(sorted(mapping.items()), separators=(",", ":"), ensure_ascii=False)
    return sha256(data.encode()).hexdigest()


def source_path(name, repo):
    # Deterministic builds can map checkout roots to /_/ (FluentValidation).
    path = Path(name)
    for prefix in (repo, Path("/_/")):
        if path.is_relative_to(prefix):
            return path.relative_to(prefix).as_posix()
    return path.as_posix()


def insert(mapping, key, value):
    if key in mapping:
        raise ValueError(f"Duplicate report location: {key}")
    mapping[key] = value


@dataclass
class Coverage:
    totals: tuple
    lines: dict
    conditions: dict


def read_xml(report, repo, module):
    """Use only the class-level line list. Coverlet repeats lines under methods."""
    doc = ET.parse(report).getroot()
    totals = tuple(int(doc.attrib[k]) for k in
                   ("lines-covered", "lines-valid", "branches-covered", "branches-valid"))
    if totals[1] == 0:
        raise ValueError(f"No coverage in {report}")
    [package] = doc.findall("packages/package")
    check_equal("module", module, package.attrib["name"].removesuffix(".dll"))
    for element in (doc, package):
        for attr, hit, count in (("line-rate", *totals[:2]), ("branch-rate", *totals[2:])):
            expected = (hit * 10000 // count) / 10000 if count else 1
            if not isclose(expected, float(element.attrib[attr]), rel_tol=1e-12):
                raise ValueError(f"{report} {attr} should be {expected}")
    [base] = doc.findall("sources/source")
    lines, conditions = {}, {}
    for cls in package.findall("classes/class"):
        file = source_path(Path(base.text or ".") / cls.attrib["filename"], repo)
        for row in cls.findall("lines/line"):
            key = file, int(row.attrib["number"])
            insert(lines, key, int(row.attrib["hits"]) > 0)
            if row.attrib.get("branch", "").lower() == "true":
                condition = row.attrib["condition-coverage"]
                match = re.fullmatch(r"([\d.]+)% \((\d+)/(\d+)\)", condition)
                if match is None:
                    raise ValueError(f"{report} {key} has invalid condition {condition}")
                hits, valid = map(int, match.groups()[1:])
                check_equal(f"{key} branch percentage", (10000 * hits // valid) / 100,
                            float(match[1]))
                insert(conditions, key, (hits, valid))
    check_equal("XML line totals", totals[:2], (sum(lines.values()), len(lines)))
    return Coverage(totals, lines, conditions)


def read_coverlet(path, repo, module, xml):
    report = json.loads(path.read_text())
    check_equal("JSON modules", [module + ".dll"], list(report))
    lines, branches = {}, {}
    for document, classes in report[module + ".dll"].items():
        file = source_path(document, repo)
        for methods in classes.values():
            for method in methods.values():
                for n, hits in method["Lines"].items():
                    insert(lines, (file, int(n)), hits > 0)
                for b in method["Branches"]:
                    key = file, b["Line"], b["Ordinal"]
                    live = b.get("IsReachable", True)
                    insert(branches, key, (b["Offset"], b["EndOffset"], b["Path"], b["Hits"] > 0,
                                           live and str(b["Line"]) in method["Lines"], live))
    check_equal("Coverlet JSON vs XML lines", lines, xml.lines)
    return branches


def read_droplet(path, repo, module):
    branches = {}
    for b in json.loads(path.read_text()):
        check_equal("branch module", module + ".dll", b["module"])
        key = source_path(b["file"], repo), b["line"], b["ordinal"]
        insert(branches, key, (b["offset"], b["target"], b["path"], b["hit"], b["listed"], b["reachable"]))
    return branches


def compare(repo, module, coverlet, droplet, cover_json, drop_json):
    """Require exact binary hit parity, including paths not taken by either run."""
    check_equal("line hits", coverlet.lines, droplet.lines)
    check_equal("Cobertura totals", coverlet.totals, droplet.totals)
    check_equal("XML conditions by line", coverlet.conditions, droplet.conditions)
    reference = read_coverlet(cover_json, repo, module, coverlet)
    measured = read_droplet(drop_json, repo, module)
    check_equal("branch endpoints, paths and hits", reference, measured)
    if not reference:
        raise ValueError("Expected branch coverage")
    taken, valid = Counter(), Counter()
    live = [value for value in reference.values() if value[5]]
    check_equal("branch totals", coverlet.totals[2:], (sum(v[3] for v in live), len(live)))
    for (file, line, _), (_, _, _, hit, listed, _) in reference.items():
        if not listed:
            continue
        valid[file, line] += 1
        taken[file, line] += hit
    check_equal("Droplet XML outcomes by line", {k: (taken[k], n) for k, n in valid.items()},
                droplet.conditions)
    return {
        "files": len({k[0] for k in coverlet.lines}),
        "lines": list(coverlet.totals[:2]), "branches": list(coverlet.totals[2:]),
        "lines_sha256": digest(coverlet.lines), "branches_sha256": digest(reference),
        "unreachable": len(reference) - len(live),
        "xml_outcomes": sum(v[1] for v in coverlet.conditions.values()),
        "xml_conditions_sha256": digest(coverlet.conditions),
    }

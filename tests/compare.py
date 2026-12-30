"""Small Coverlet regression run using the real-world benchmark comparator."""
import os
from pathlib import Path
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "benchmarks/real"))
from run import audit, binaries


os.chdir(ROOT)
os.environ["DOTNET_CLI_UI_LANGUAGE"] = "en-US"
for config in ("Debug", "Release"):
    subprocess.run(["dotnet", "build", "tests/Suite", "-c", config], check=True)
    suite = ROOT / f"tests/Suite/bin/{config}/net8.0/Suite.dll"
    with tempfile.TemporaryDirectory() as tmp:
        result, _, report = audit((ROOT, suite, "Decisions"), Path(tmp), binaries(suite.parent))
        print(config, report.totals)
        assert 0 < result["branches"][0] < result["branches"][1]
        assert 0 < result["lines"][0] < result["lines"][1]
print("Coverlet comparison passed")

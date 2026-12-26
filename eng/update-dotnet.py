#!/usr/bin/env python3
"""Moves guardrails to the latest .NET release. With --check, exits 1 if it is not already there."""
import json
import re
import sys
import urllib.request
from pathlib import Path

INDEX = "https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json"
ROOT = Path(__file__).resolve().parent.parent
VERSIONS = ROOT / "src/Guardrails.Build/Sdk/Versions.props"
FILES = {
    VERSIONS: [
        (r"(<GuardrailsDotNetVersion [^>]*>)[^<]*", "channel-version"),
        (r"(<GuardrailsMinimumSdkVersion [^>]*>)[^<]*", "latest-sdk"),
    ],
    ROOT / "global.json": [(r'("version": ")[^"]*', "latest-sdk")],
    ROOT / "src/Guardrails.Build/Guardrails.Build.csproj": [(r"(<TargetFramework>net)[^<]*", "channel-version")],
}

with urllib.request.urlopen(INDEX, timeout=30) as response:
    releases = json.load(response)["releases-index"]
# "active" leaves out previews, release candidates and versions in maintenance.
latest = max(
    (r for r in releases if r["support-phase"] == "active"),
    key=lambda r: tuple(map(int, r["channel-version"].split("."))),
)

outdated = []
for path, edits in FILES.items():
    before = after = path.read_text()
    for pattern, key in edits:
        after, count = re.subn(pattern, lambda m: m[1] + latest[key], after)
        if count != 1:
            sys.exit(f"{path}: expected one match for {pattern}, found {count}")
    if after != before:
        outdated.append(str(path.relative_to(ROOT)))
        if "--check" not in sys.argv:
            path.write_text(after)

print(f"Latest is .NET {latest['channel-version']}, SDK {latest['latest-sdk']}.")
if outdated:
    print(("Outdated: " if "--check" in sys.argv else "Updated: ") + ", ".join(outdated))
    sys.exit("--check" in sys.argv)
print("Up to date.")

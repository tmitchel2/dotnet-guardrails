#!/usr/bin/env python3
"""Checks what the compiler cannot see of a repository's verification ledger. See rules/VERIFICATION.md.

check-verification.py DIR --root ROOT                    checks the ledger against the whole repository and its history
check-verification.py DIR --root ROOT --tighten          also raises BASELINE.json to what there is now
  --removed FILE[,FILE]                                  files that were deleted on purpose
check-verification.py DIR --root ROOT --faults COMMAND FILE...
                                                         puts faults in files, and records the results
check-verification.py DIR --root ROOT --proofs COMMAND --models COMMAND
                                                         also runs every proof and model that is named as evidence

A COMMAND is run in ROOT for each file, with {file} and {evidence} (its tests, separated by commas) filled in. One for
faults prints a CSV with the columns fault,result, where result is caught or missed. The others only have to succeed.
"""
import argparse
import collections
import csv
import hashlib
import io
import json
import pathlib
import re
import shlex
import subprocess
import sys

STRENGTH = {"Todo": 0, "Tested": 1, "Measured": 2, "Certified": 2, "Modelled": 2, "Proved": 3}
FAULTY = ("Modelled", "Certified", "Measured", "Tested")
FAULT_COLUMNS = ["file", "version", "evidence_version", "fault", "result", "reason"]
TEST = re.compile(r"\[(?:\w+,\s*)*(?:TestMethod|DataTestMethod|Fact|Theory|Test|TestCase)\b")
CASE = re.compile(r"\[(?:DataRow|InlineData|TestCase)\(")


def weaker(group, before):
    if group == before:
        return False
    if group == "Trusted":
        return before != "Todo"
    if before == "Trusted":
        return group == "Todo"
    return STRENGTH.get(group, -1) < STRENGTH[before]


def pattern(text):
    escaped = re.escape(text).replace(r"\*\*/", "(?:.*/)?").replace(r"\*\*", ".*").replace(r"\*", "[^/]*")
    return re.compile(f"^{escaped}$")


class Verification:
    def __init__(self, directory, root):
        self.root = pathlib.Path(root).resolve()
        self.directory = pathlib.Path(directory).resolve()
        self.areas = self.read("AREAS.csv")
        self.ledger = self.read("LEDGER.csv")
        self.faults = self.read("FAULTS.csv")
        self.rows = {row["file"]: row for row in self.ledger}
        listed = self.git("ls-files", "--cached", "--others", "--exclude-standard", "*.cs").split("\n")
        self.sources = sorted(f for f in set(listed) if f and (self.root / f).is_file())

    def git(self, *arguments):
        return subprocess.run(["git", *arguments], cwd=self.root, capture_output=True, text=True, check=True).stdout

    def read(self, name):
        with (self.directory / name).open(encoding="utf-8-sig", newline="") as file:
            return list(csv.DictReader(file))

    def version(self, *files):
        """The same as the analyzer's, so that a byte order mark or line endings do not count as a change."""
        text = "".join((self.root / f).read_bytes().decode("utf-8-sig").replace("\r\n", "\n") for f in files)
        return hashlib.sha256(text.encode()).hexdigest()[:12]

    def evidence(self, file):
        for item in filter(None, (part.strip() for part in self.rows[file]["evidence"].split(";"))):
            kind, _, target = item.partition(":")
            path, _, test = target.partition("#")
            yield kind, path, test

    def evidence_version(self, file):
        return self.version(*sorted({path for _, path, _ in self.evidence(file) if (self.root / path).is_file()}))

    def counts(self):
        text = [(self.root / f).read_text(encoding="utf-8-sig") for f in self.sources]
        return {"tests": sum(len(TEST.findall(t)) for t in text), "testCases": sum(len(CASE.findall(t)) for t in text)}

    def file_errors(self):
        for file, count in collections.Counter(row["file"] for row in self.ledger).items():
            if count > 1:
                yield f"{file}: in the ledger {count} times"
            if file not in self.sources:
                yield f"{file}: in the ledger, but does not exist"
        patterns = [pattern(row["pattern"]) for row in self.areas]
        for row in self.areas:
            if not any(pattern(row["pattern"]).match(f) for f in self.sources):
                yield f"{row['pattern']}: no file is like this pattern of area '{row['area']}'"
        for file in self.sources:
            if file not in self.rows and any(p.match(file) for p in patterns):
                yield f"{file}: in a verified area, but not in the ledger"

    def evidence_errors(self):
        for file in self.rows:
            for kind, path, test in self.evidence(file):
                if not (self.root / path).is_file():
                    yield f"{file}: its {kind} {path} does not exist"
                elif test and not re.search(rf"\b{re.escape(test.split('.')[-1])}\s*\(", (self.root / path).read_text(encoding="utf-8-sig")):
                    yield f"{file}: its {kind} {path} has no test {test}"

    def fault_errors(self):
        rows = collections.defaultdict(list)
        for row in self.faults:
            rows[row["file"]].append(row)
        for file in rows.keys() - self.rows.keys():
            yield f"{file}: has fault results, but is not in the ledger"
        for file, row in self.rows.items():
            if row["group"] not in FAULTY or file not in self.sources:
                continue
            if not any(not r["fault"] for r in rows[file]):
                yield f"{file}: has no fault results"
            elif any(r["version"] != self.version(file) for r in rows[file]):
                yield f"{file}: changed since faults were tried"
            elif any(r["evidence_version"] != self.evidence_version(file) for r in rows[file]):
                yield f"{file}: its evidence changed since faults were tried"
            for r in rows[file]:
                if r["fault"] and not r["reason"].strip():
                    yield f"{file}: missed without a reason: {r['fault']}"

    def pending_errors(self):
        """The switch is for one build, so must not be left in a project."""
        for file in self.git("ls-files", "*.props", "*.targets", "*.csproj").split():
            path = self.root / file
            if path.is_file() and "<GuardrailsFaultsPending" in path.read_text(encoding="utf-8-sig"):
                yield f"{file}: sets GuardrailsFaultsPending, which is only for the command line"

    def baseline(self):
        path = self.directory / "BASELINE.json"
        return json.loads(path.read_text()) if path.is_file() else {"counts": {}, "files": {}}

    def committed_baselines(self):
        path = (self.directory / "BASELINE.json").relative_to(self.root).as_posix()
        if subprocess.run(["git", "rev-parse", "-q", "--verify", "HEAD"], cwd=self.root, capture_output=True).returncode:
            return
        for commit in self.git("log", "--format=%H", "--", path).split():
            shown = subprocess.run(["git", "show", f"{commit}:{path}"], cwd=self.root, capture_output=True, text=True)
            if shown.returncode == 0:
                yield json.loads(shown.stdout)

    def baseline_errors(self, removed):
        baseline = self.baseline()
        yield from loosened(baseline, {"counts": self.counts(), "files": self.groups()}, removed)
        for old in self.committed_baselines():
            for error in loosened(old, baseline, removed):
                yield f"the baseline was loosened: {error}"

    def groups(self):
        return {file: row["group"] for file, row in self.rows.items()}

    def tighten(self):
        now = {"counts": self.counts(), "files": self.groups()}
        (self.directory / "BASELINE.json").write_text(json.dumps(now, indent=1, sort_keys=True) + "\n")

    def record(self, command, files):
        old = {(row["file"], row["fault"]): row["reason"] for row in self.faults}
        for file in files:
            output = self.run(command, file)
            if output is None:
                return f"{file}: the command for faults failed"
            results = list(csv.DictReader(io.StringIO(output)))
            if not results or any(set(r) != {"fault", "result"} or r["result"] not in ("caught", "missed") for r in results):
                return f"{file}: the command for faults did not print fault,result with caught or missed"
            versions = {"file": file, "version": self.version(file), "evidence_version": self.evidence_version(file)}
            caught = sum(r["result"] == "caught" for r in results)
            missed = [r["fault"] for r in results if r["result"] == "missed"]
            rows = [{**versions, "fault": "", "result": f"{caught} caught", "reason": ""}]
            rows += [{**versions, "fault": f, "result": "missed", "reason": old.get((file, f), "")} for f in missed]
            self.faults = [row for row in self.faults if row["file"] != file] + rows
            with (self.directory / "FAULTS.csv").open("w", newline="") as out:
                writer = csv.DictWriter(out, FAULT_COLUMNS, lineterminator="\n")
                writer.writeheader()
                writer.writerows(sorted(self.faults, key=lambda row: (row["file"], row["fault"])))
            print(f"{file}: {caught} caught, {len(missed)} missed")
        return None

    def run(self, command, file):
        tests = ",".join(f"{path}#{test}" for _, path, test in self.evidence(file) if test) if file in self.rows else ""
        arguments = [part.replace("{file}", file).replace("{evidence}", tests) for part in shlex.split(command)]
        done = subprocess.run(arguments, cwd=self.root, stdout=subprocess.PIPE, text=True)
        return done.stdout if done.returncode == 0 else None

    def run_errors(self, kind, command):
        for path in sorted({path for file in self.rows for k, path, _ in self.evidence(file) if k == kind}):
            print(f"{kind} {path}")
            if self.run(command, path) is None:
                yield f"{path}: the {kind} failed"


def loosened(old, new, removed):
    for name, count in old["counts"].items():
        if new["counts"].get(name, 0) < count:
            yield f"{name} fell from {count} to {new['counts'].get(name, 0)}"
    for file, before in old["files"].items():
        group = new["files"].get(file)
        if group is None:
            if file not in removed:
                yield f"{file}: was {before}, and is gone. If it was deleted on purpose, use --tighten --removed {file}"
        elif weaker(group, before):
            yield f"{file}: was {before}, and is {group}"


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("directory")
    parser.add_argument("files", nargs="*")
    parser.add_argument("--root", required=True)
    parser.add_argument("--tighten", action="store_true")
    parser.add_argument("--removed", default="")
    parser.add_argument("--faults")
    parser.add_argument("--proofs")
    parser.add_argument("--models")
    options = parser.parse_intermixed_args()
    verification = Verification(options.directory, options.root)

    if options.faults:
        unknown = [f for f in options.files if verification.rows.get(f, {}).get("group") not in FAULTY]
        error = f"not in a group that is tried with faults: {', '.join(unknown)}" if unknown else verification.record(options.faults, options.files)
        if error:
            print(error, file=sys.stderr)
        return 1 if error else 0

    errors = [*verification.file_errors(), *verification.evidence_errors(), *verification.fault_errors(), *verification.pending_errors()]
    errors += verification.baseline_errors(set(filter(None, options.removed.split(","))))
    if options.proofs:
        errors += verification.run_errors("proof", options.proofs)
    if options.models:
        errors += verification.run_errors("model", options.models)

    totals = collections.Counter(row["group"] for row in verification.ledger)
    print(", ".join(f"{totals[group]} {group}" for group in ("Proved", "Modelled", "Certified", "Measured", "Tested", "Trusted", "Todo")))
    if errors:
        print("\n".join(errors), file=sys.stderr)
        return 1
    if options.tighten:
        verification.tighten()
    return 0


if __name__ == "__main__":
    sys.exit(main())

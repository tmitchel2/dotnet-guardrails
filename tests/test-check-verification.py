#!/usr/bin/env python3
"""Breaks a small ledger in each way that check-verification.py should notice, and checks that it does."""
import json
import pathlib
import subprocess
import sys
import tempfile

SCRIPT = pathlib.Path(__file__).resolve().parent.parent / "src/Guardrails.Build/tools/check-verification.py"
FAULTS = "python3 -c \"print('fault,result');print('one,caught');print('two,RESULT')\""


class Repository:
    def __init__(self, root):
        self.root = pathlib.Path(root)
        self.write("A/One.cs", "class One { int Get(int x) => x + 1; }\n")
        self.write("A/Data.cs", "class Data { }\n")
        self.write("T/OneTests.cs", "class OneTests { [TestMethod] public void Adds() { } [TestMethod] public void AddsAny() { } }\n")
        self.write("v/AREAS.csv", "area,state,pattern\na,in-progress,A/**\n")
        self.write("v/LEDGER.csv", "file,area,group,target,evidence,note\nA/Data.cs,a,Trusted,,,\n"
                   "A/One.cs,a,Tested,,case:T/OneTests.cs#OneTests.Adds; property:T/OneTests.cs#OneTests.AddsAny,\n")
        self.write("v/FAULTS.csv", "file,version,evidence_version,fault,result,reason\n")
        self.git("init", "-q")
        assert self.run("--faults", FAULTS.replace("RESULT", "caught"), "A/One.cs")[0] == 0
        assert self.run("--tighten")[0] == 0, self.run()
        self.commit()

    def git(self, *arguments):
        subprocess.run(["git", "-c", "user.name=t", "-c", "user.email=t@example.com", *arguments], cwd=self.root, check=True, capture_output=True)

    def commit(self):
        self.git("add", "-A")
        self.git("commit", "-qm", "x")

    def write(self, name, text):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)

    def replace(self, name, old, new):
        text = (self.root / name).read_text()
        assert old in text, (name, old)
        self.write(name, text.replace(old, new))

    def run(self, *arguments):
        done = subprocess.run([sys.executable, SCRIPT, self.root / "v", *arguments, "--root", self.root], capture_output=True, text=True)
        return done.returncode, done.stdout + done.stderr


def loosen(repository):
    baseline = json.loads((repository.root / "v/BASELINE.json").read_text())
    baseline["files"]["A/One.cs"] = "Todo"
    repository.write("v/BASELINE.json", json.dumps(baseline))


CASES = {
    "nothing": (lambda r: None, None),
    "line endings and a byte order mark": (lambda r: (r.root / "A/One.cs").write_bytes(b"\xef\xbb\xbf" + (r.root / "A/One.cs").read_bytes().replace(b"\n", b"\r\n")), None),
    "a file is not listed": (lambda r: r.write("A/Two.cs", "class Two { }\n"), "A/Two.cs: in a verified area"),
    "a file is gone": (lambda r: (r.root / "A/Data.cs").unlink(), "A/Data.cs: in the ledger, but does not exist"),
    "a file is listed twice": (lambda r: r.replace("v/LEDGER.csv", "A/Data.cs,a,Trusted,,,\n", "A/Data.cs,a,Trusted,,,\n" * 2), "in the ledger 2 times"),
    "a pattern has no files": (lambda r: r.replace("v/AREAS.csv", "A/**\n", "A/**\na,in-progress,B/*.cs\n"), "B/*.cs: no file is like this"),
    "a file changed": (lambda r: r.replace("A/One.cs", "+ 1", "+ 2"), "changed since faults were tried"),
    "a test changed": (lambda r: r.replace("T/OneTests.cs", "Adds() { }", "Adds() { return; }"), "its evidence changed since faults"),
    "a test file is gone": (lambda r: (r.root / "T/OneTests.cs").unlink(), "its case T/OneTests.cs does not exist"),
    "a test is gone": (lambda r: r.replace("T/OneTests.cs", "Adds()", "Subtracts()"), "has no test OneTests.Adds"),
    "there are fewer tests": (lambda r: r.replace("T/OneTests.cs", "[TestMethod] public void AddsAny", "public void AddsAny"), "tests fell from 2 to 1"),
    "a fault is missed": (lambda r: r.run("--faults", FAULTS.replace("RESULT", "missed"), "A/One.cs"), "missed without a reason: two"),
    "a missed fault has a reason": (lambda r: (r.run("--faults", FAULTS.replace("RESULT", "missed"), "A/One.cs"), r.replace("v/FAULTS.csv", "two,missed,", "two,missed,Same result")), None),
    "a group is weaker": (lambda r: r.replace("v/LEDGER.csv", "Tested,,", "Todo,Tested,"), "was Tested, and is Todo"),
    "the baseline is loosened": (loosen, "the baseline was loosened: A/One.cs"),
    "the loosened baseline is committed": (lambda r: (loosen(r), r.commit()), "the baseline was loosened: A/One.cs"),
    "the switch is left on": (lambda r: (r.write("A/A.csproj", "<GuardrailsFaultsPending>true</GuardrailsFaultsPending>"), r.commit()), "sets GuardrailsFaultsPending"),
}


def main():
    failed = 0
    for name, (change, expected) in CASES.items():
        with tempfile.TemporaryDirectory() as root:
            repository = Repository(root)
            change(repository)
            code, output = repository.run()
            passed = code == 0 if expected is None else code == 1 and expected in output
            failed += not passed
            print(f"{'pass' if passed else 'FAIL'}  {name}{'' if passed else ': ' + output}")
    with tempfile.TemporaryDirectory() as root:
        repository = Repository(root)
        repository.write("v/p.dfy", "")
        repository.replace("v/LEDGER.csv", "A/Data.cs,a,Trusted,,,", "A/Data.cs,a,Trusted,,proof:v/p.dfy,")
        for command, expected in (("true {file}", 0), ("false {file}", 1)):
            code, output = repository.run("--proofs", command)
            failed += code != expected
            print(f"{'pass' if code == expected else 'FAIL'}  proofs run with {command}: {output.strip()}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())

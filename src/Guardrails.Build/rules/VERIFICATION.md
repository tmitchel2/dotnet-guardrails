# Verifying a repository in parts

GR0014 to GR0027 hold each file in a chosen area to stated evidence. Code outside those areas gets no diagnostics.

## Turn it on

In `Directory.Build.props`:

```xml
<GuardrailsRepositoryDirectory>$(MSBuildThisFileDirectory)</GuardrailsRepositoryDirectory>
<GuardrailsVerificationDirectory>$(MSBuildThisFileDirectory)verification</GuardrailsVerificationDirectory>
```

A repository that keeps its own build settings can have only these rules. Import `Sdk/Analyzers.targets` instead of `Sdk.props` and `Sdk.targets`, and opt out of the other rules in it:

```xml
<GuardrailsSuppress>GR0012;GR0013;GR0028;GR0030;GR0034</GuardrailsSuppress>
```

## The files

Paths start from `GuardrailsRepositoryDirectory`, with `/` between folders.

| File | Columns |
|---|---|
| `AREAS.csv` | `area,state,pattern`. The state is `in-progress` or `complete`. An area can have several rows. In a pattern, `*` is any part of a name and `**` is any folders |
| `LEDGER.csv` | `file,area,group,target,evidence,note`. Only `Todo` files have a target: the group they are to be in |
| `FAULTS.csv` | `file,version,evidence_version,fault,result,reason`. A row without a fault says how many were caught, and each that was missed has its own. Written by the script, except for reasons |
| `BASELINE.json` | The group of each file, and how many tests there are. Written by the script |

Evidence is `kind:path` or `kind:path#Class.Method`, with `;` between several.

## The groups

| Group | For | Evidence |
|---|---|---|
| `Proved` | Integer and decision logic | `proof`: the proof that the code is generated from |
| `Modelled` | Threads that wait on each other | `model`: a specification, and `trace`: a test that checks recorded runs against it |
| `Certified` | Results that are easier to check than to compute | `certificate`: the file of a checker, itself verified, and `case`: a test that uses it |
| `Measured` | Formulas and numerical methods | Two of `exact` (exact arithmetic), `manufactured` (a known solution, at its theoretical order), `independent` (another implementation) and `reference` (a published value) |
| `Tested` | Conversions and parsing | `case`: tests of every case, and `property`: tests of any input |
| `Trusted` | Data and wiring without logic | None |
| `Todo` | Files not verified yet | None |

## What checks what

| Checked by | What |
|---|---|
| The compiler | GR0014 to GR0027, in the projects that are built |
| `tools/check-verification.py` | Files in no project, evidence that is not C#, tests that changed since faults were tried, a baseline that was loosened in any commit, fewer tests than before, and running proofs, models and faults |
| A reviewer | Whether a reference is independent of the code, whether a factor is judged on cases it was not fitted to, whether every case is named, whether a reason or the source of a tolerance is true, and whether a named test is the kind of evidence it is said to be |

The script does not come with a tool that puts in faults. `--faults` runs the one you give it.

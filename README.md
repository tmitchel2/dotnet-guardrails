# dotnet-guardrails

Shared .NET build settings, and rules that check them. When a rule fails, the build error says what to do and names a page with the full fix, so a person or a coding agent can put it right.

| Rule | Checks |
|---|---|
| [GR0001](src/Guardrails.Build/rules/GR0001.md) | Projects target the latest .NET, or later |
| [GR0002](src/Guardrails.Build/rules/GR0002.md) | The build uses a current SDK |
| [GR0003](src/Guardrails.Build/rules/GR0003.md) | Analyzers and warnings as errors are on |
| [GR0004](src/Guardrails.Build/rules/GR0004.md) | Every Microsoft rule is on (`latest-all`) |
| [GR0005](src/Guardrails.Build/rules/GR0005.md) | The build checks code style |
| [GR0006](src/Guardrails.Build/rules/GR0006.md) | Nullable reference types are on |
| [GR0007](src/Guardrails.Build/rules/GR0007.md) | `NoWarn` and `WarningsNotAsErrors` hide nothing, least of all a crashed analyzer |
| [GR0008](src/Guardrails.Build/rules/GR0008.md) | Config files give a reason for weakening a rule |
| [GR0009](src/Guardrails.Build/rules/GR0009.md) | Packages are checked for known vulnerabilities |
| [GR0010](src/Guardrails.Build/rules/GR0010.md) | The compiler's strict mode is on |
| [GR0011](src/Guardrails.Build/rules/GR0011.md) | Code gives a reason for hiding a warning |
| [GR0012](src/Guardrails.Build/rules/GR0012.md) | Code has no comments |
| [GR0013](src/Guardrails.Build/rules/GR0013.md) | Namespaces do not refer to each other in a cycle |
| [GR0014](src/Guardrails.Build/rules/GR0014.md) | Verification files can be read |
| [GR0015](src/Guardrails.Build/rules/GR0015.md) | Files in a verified area are in the ledger |
| [GR0016](src/Guardrails.Build/rules/GR0016.md) | Files are in the ledger once |
| [GR0017](src/Guardrails.Build/rules/GR0017.md) | Files in the ledger exist |
| [GR0018](src/Guardrails.Build/rules/GR0018.md) | Complete areas have nothing to do |
| [GR0019](src/Guardrails.Build/rules/GR0019.md) | Trusted files have no logic |
| [GR0020](src/Guardrails.Build/rules/GR0020.md) | Proved files are generated |
| [GR0021](src/Guardrails.Build/rules/GR0021.md) | Verified files have the evidence that their group needs |
| [GR0022](src/Guardrails.Build/rules/GR0022.md) | Verified files are tried with faults |
| [GR0023](src/Guardrails.Build/rules/GR0023.md) | Fault results are for the current file |
| [GR0024](src/Guardrails.Build/rules/GR0024.md) | Missed faults have a reason |
| [GR0025](src/Guardrails.Build/rules/GR0025.md) | Verification does not get weaker |
| [GR0026](src/Guardrails.Build/rules/GR0026.md) | Tests named as evidence exist |
| [GR0027](src/Guardrails.Build/rules/GR0027.md) | Tolerances say where they come from. Off by default |
| [GR0028](src/Guardrails.Build/rules/GR0028.md) | Code gets the time from a `TimeProvider` |
| [GR0029](src/Guardrails.Build/rules/GR0029.md) | Code does not use what the repository bans, in `BANNED.csv` |
| [GR0030](src/Guardrails.Build/rules/GR0030.md) | Each type has a file with its name |
| [GR0031](src/Guardrails.Build/rules/GR0031.md) | Code does not hide rules that are settled for the whole repository |
| [GR0032](src/Guardrails.Build/rules/GR0032.md) | Projects refer to each project that they use |
| [GR0033](src/Guardrails.Build/rules/GR0033.md) | References between projects are listed in `REFERENCES.csv` |
| [GR0034](src/Guardrails.Build/rules/GR0034.md) | Exceptions in code are counted in `EXCEPTIONS.csv` |

GR0014 to GR0027 are for a repository that keeps a [verification ledger](src/Guardrails.Build/rules/VERIFICATION.md), and say nothing in others.

The latest .NET version is written in [Versions.props](src/Guardrails.Build/Sdk/Versions.props), so builds never look it up online.

Guardrails sets everything these rules ask for, so a new project needs no settings of its own. If projects refer to each other, the first build says what to put in `REFERENCES.csv`. A rule reports a project that weakens one.

In a repository that uses [Roslynator](https://github.com/dotnet/roslynator), its rules are on too.

A few rules are off, with reasons, in [Guardrails.globalconfig](src/Guardrails.Build/Sdk/Guardrails.globalconfig) and, for test projects, [Guardrails.Tests.globalconfig](src/Guardrails.Build/Sdk/Guardrails.Tests.globalconfig). A repository's `.editorconfig` can turn them back on.

## Use it as a submodule

```bash
git submodule add https://github.com/tmitchel2/dotnet-guardrails guardrails
```

`Directory.Build.props`:

```xml
<Project>
  <Import Project="$(MSBuildThisFileDirectory)guardrails/src/Guardrails.Build/Sdk/Sdk.props" />
</Project>
```

`Directory.Build.targets`:

```xml
<Project>
  <Import Project="$(MSBuildThisFileDirectory)guardrails/src/Guardrails.Build/Sdk/Sdk.targets" />
</Project>
```

If these files are in a subfolder such as `src`, adjust the path. CI must check out submodules.

## Use it as a package

The package is an MSBuild SDK, because an ordinary package loads too late to set the target framework. It is not published yet.

`global.json`:

```json
{ "msbuild-sdks": { "Guardrails.Build": "0.7.0" } }
```

`Directory.Build.props` has `<Import Project="Sdk.props" Sdk="Guardrails.Build" />`, and `Directory.Build.targets` has `<Import Project="Sdk.targets" Sdk="Guardrails.Build" />`.

## In each project

```xml
<TargetFramework>$(GuardrailsTargetFramework)</TargetFramework>
```

## Opt out of a rule

Every rule is on as soon as guardrails is referenced. To opt out, list the rules to turn off, and say why:

```xml
<!-- The host only supports .NET 10. -->
<GuardrailsSuppress>$(GuardrailsSuppress);GR0001</GuardrailsSuppress>
```

Put it in a `PropertyGroup` in a project file for that project, or in `Directory.Build.props` for the whole repository. Remove it to opt back in.

## Tell your agent

Add this to the repository's `AGENTS.md` or `CLAUDE.md`:

> Build errors starting with `GR` come from dotnet-guardrails. Read the page named in the error before editing. Fix the cause; do not suppress a rule without asking.

If you make the same correction twice, see [how to turn it into a rule](src/Guardrails.Build/rules/CORRECTIONS.md).

## Files that a repository can have

All go in its root, and each is only needed once a rule asks for it.

| File | Says | Rule |
|---|---|---|
| `REFERENCES.csv` | Which project refers to which | [GR0033](src/Guardrails.Build/rules/GR0033.md) |
| `BANNED.csv` | What not to use, and what to use instead | [GR0029](src/Guardrails.Build/rules/GR0029.md) |
| `EXCEPTIONS.csv` | How often code may hide each rule | [GR0034](src/Guardrails.Build/rules/GR0034.md) |

## Work on this repository

See [AGENTS.md](AGENTS.md).

## Licence

[MIT](LICENSE)

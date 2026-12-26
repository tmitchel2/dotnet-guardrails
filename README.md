# dotnet-guardrails

Shared .NET build settings, and rules that check them. When a rule fails, the build error says what to do and names a page with the full fix, so a person or a coding agent can put it right.

| Rule | Checks |
|---|---|
| [GR0001](src/Guardrails.Build/rules/GR0001.md) | Projects target the latest .NET |
| [GR0002](src/Guardrails.Build/rules/GR0002.md) | The build uses a current SDK |
| [GR0003](src/Guardrails.Build/rules/GR0003.md) | Analyzers and warnings as errors are on |

It also turns on nullable reference types, the latest C# version, the recommended .NET analyzers and code style checks. A project can override these defaults.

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
{ "msbuild-sdks": { "Guardrails.Build": "0.1.0" } }
```

`Directory.Build.props` has `<Import Project="Sdk.props" Sdk="Guardrails.Build" />`, and `Directory.Build.targets` has `<Import Project="Sdk.targets" Sdk="Guardrails.Build" />`.

## In each project

```xml
<TargetFramework>$(GuardrailsTargetFramework)</TargetFramework>
```

## Tell your agent

Add this to the repository's `AGENTS.md` or `CLAUDE.md`:

> Build errors starting with `GR` come from dotnet-guardrails. Read the page named in the error before editing. Fix the cause; do not suppress a rule without asking.

## Work on this repository

See [AGENTS.md](AGENTS.md).

## Licence

[MIT](LICENSE)

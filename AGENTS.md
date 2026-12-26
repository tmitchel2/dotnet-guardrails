# Working on dotnet-guardrails

- `src/Guardrails.Build/Sdk`: the settings (`Sdk.props`) and checks (`Sdk.targets`). The submodule and the package use these same files.
- `src/Guardrails.Analyzers`: rules that need to read C# code. A submodule builds it from source, and the package includes it built.
- `src/Guardrails.Build/rules`: one page per rule, included in the package.
- `tests/run.sh`: builds small projects both ways and checks which rules are reported.
- `eng/update-dotnet.py`: moves to the latest .NET release. With `--check`, only reports whether there is one.

Every rule is on by default, and can be opted out of with `GuardrailsSuppress`.

To add a rule: add a violation to `Sdk.targets` or an analyzer, a page with Why, Fix, Check and Exception, a row in the README, and tests for a project that breaks it, one that does not, and one that opts out.

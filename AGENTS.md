# Working on dotnet-guardrails

- `src/Guardrails.Build/Sdk`: the settings (`Sdk.props`) and checks (`Sdk.targets`, and `Analyzers.targets` for those that need an analyzer). The submodule and the package use these same files.
- `src/Guardrails.Analyzers`: rules that need to read C# code. A submodule builds it from source, and the package includes it built.
- `src/Guardrails.Build/rules`: one page per rule, included in the package.
- `src/Guardrails.Build/tools`: what a verification ledger needs beyond the compiler, included in the package.
- `tests/run.sh`, `tests/design.sh`, `tests/exceptions.sh`, `tests/references.sh` and `tests/verification.sh`: build small projects both ways and check which rules are reported. They can run at the same time.
- `tests/vanilla.sh`: makes new projects with `dotnet new`, applies guardrails, then breaks and fixes the rules. It can run at the same time as the others.
- `tests/test-check-verification.py`: tests the tool.
- `eng/update-dotnet.py`: moves to the latest .NET release. With `--check`, only reports whether there is one.

Every rule is on by default, except GR0027, and can be opted out of with `GuardrailsSuppress`.

Before adding a rule, check that nothing stronger would do: see `src/Guardrails.Build/rules/CORRECTIONS.md`.

To add a rule: add a violation to `Sdk.targets` or an analyzer, a page with Why, Fix, Check and Exception, a row in the README, and tests for a project that breaks it, one that does not, and one that opts out. Break and fix it in `tests/vanilla.sh` too.

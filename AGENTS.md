# Working on dotnet-guardrails

- `src/Guardrails.Build/Sdk`: the settings (`Sdk.props`) and checks (`Sdk.targets`). The submodule and the package use these same files.
- `src/Guardrails.Build/rules`: one page per rule, included in the package.
- `tests/run.sh`: builds small projects both ways and checks which rules are reported.
- `eng/update-dotnet.py`: moves to the latest .NET release. With `--check`, only reports whether there is one.

To add a rule: add a violation to `Sdk.targets`, a page with Why, Fix, Check and Exception, a row in the README, and tests for both a project that breaks it and one that does not.

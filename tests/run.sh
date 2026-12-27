#!/bin/bash
# Tests every rule except those for a verification ledger, which verification.sh tests.
source "$(dirname "${BASH_SOURCE[0]}")/cases.sh"

case_ latest none "$LATEST" $SDK
case_ old-target GR0001 '<TargetFramework>net10.0</TargetFramework>' $SDK
case_ old-targets GR0001 '<TargetFrameworks>net10.0;netstandard2.0</TargetFrameworks>' $SDK
wait
case_ netstandard-check none '<TargetFramework>netstandard2.0</TargetFramework>' $SDK -t:GuardrailsCheck --no-restore
case_ several-targets none '<TargetFrameworks>$(GuardrailsTargetFramework);net10.0</TargetFrameworks>' $SDK -t:GuardrailsCheck --no-restore
case_ old-sdk GR0002 "$LATEST" -p:GuardrailsMinimumSdkVersion=99.0.100
wait
case_ newer-target none '<TargetFramework>net12.0</TargetFramework>' $SDK -t:GuardrailsCheck --no-restore
case_ newer-targets none '<TargetFrameworks>net12.0;net10.0</TargetFrameworks>' $SDK -t:GuardrailsCheck --no-restore
case_ no-sdk-rule none "$LATEST<GuardrailsSuppress>GR0002</GuardrailsSuppress>" -p:GuardrailsMinimumSdkVersion=99.0.100
wait
case_ old-core GR0001 '<TargetFramework>netcoreapp3.1</TargetFramework>' $SDK -t:GuardrailsCheck --no-restore
case_ no-target-rule none '<TargetFramework>net10.0</TargetFramework><GuardrailsSuppress>GR0001</GuardrailsSuppress>' $SDK -t:GuardrailsCheck --no-restore
case_ no-rules none '<TargetFramework>net10.0</TargetFramework><RunAnalyzers>false</RunAnalyzers><GuardrailsSuppress>GR0001;GR0002;GR0003</GuardrailsSuppress>' -p:GuardrailsMinimumSdkVersion=99.0.100 -t:GuardrailsCheck --no-restore
wait
case_ analysis-off GR0003 "$LATEST<RunAnalyzers>false</RunAnalyzers>" $SDK
case_ suppressed none "$LATEST<RunAnalyzers>false</RunAnalyzers><GuardrailsSuppress>GR0003</GuardrailsSuppress>" $SDK
case_ all GR0001,GR0002,GR0003 '<TargetFramework>net10.0</TargetFramework><TreatWarningsAsErrors>false</TreatWarningsAsErrors>' -p:GuardrailsMinimumSdkVersion=99.0.100
wait

case_ recommended GR0004 "$LATEST<AnalysisLevel>latest-Recommended</AnalysisLevel>" $SDK
case_ old-level GR0004 "$LATEST<AnalysisLevel>10.0-all</AnalysisLevel>" $SDK
case_ weak-category GR0004 "$LATEST<AnalysisModeSecurity>None</AnalysisModeSecurity>" $SDK
wait
case_ level-and-mode none "$LATEST<AnalysisLevel>latest</AnalysisLevel><AnalysisMode>All</AnalysisMode>" $SDK
case_ no-style GR0005 "$LATEST<EnforceCodeStyleInBuild>false</EnforceCodeStyleInBuild>" $SDK
case_ no-style-level GR0005 "$LATEST<AnalysisLevelStyle></AnalysisLevelStyle>" $SDK
case_ no-nullable GR0006 "$LATEST<Nullable>disable</Nullable>" $SDK
wait
case_ no-warn GR0007 "$LATEST<NoWarn>\$(NoWarn);CA1000,CA1001</NoWarn>" $SDK
case_ not-as-errors GR0007 "$LATEST<WarningsNotAsErrors>NU1901</WarningsNotAsErrors>" $SDK
case_ allowed-no-warn none "$LATEST<NoWarn>\$(NoWarn);NU5104</NoWarn><GuardrailsAllowedNoWarn>NU5104</GuardrailsAllowedNoWarn>" $SDK
wait
case_ no-audit GR0009 "$LATEST<NuGetAuditMode>direct</NuGetAuditMode>" $SDK
CONFIG=$'[*.cs]\n# CA1000: Static members\ndotnet_diagnostic.CA1000.severity = none' case_ weak-rule GR0008 "$LATEST" $SDK
CONFIG=$'[*.cs]\ncsharp_prefer_braces = true:silent' case_ weak-option GR0008 "$LATEST" $SDK
wait
CONFIG=$'[*.cs]\n# Reason: testing.\ndotnet_diagnostic.CA1000.severity = none\ncsharp_prefer_braces = true:silent' case_ explained none "$LATEST" $SDK
CONFIG=$'[*.cs]\n# Reason: testing.\ndotnet_diagnostic.CA1000.severity = none\n\ndotnet_diagnostic.CA1001.severity = none' case_ partly-explained GR0008 "$LATEST" $SDK
CONFIG=$'[*.cs]\ndotnet_diagnostic.CA1000.severity = none' case_ several-problems GR0004,GR0008 "$LATEST<AnalysisLevel>latest</AnalysisLevel>" $SDK
wait
CONFIG=$'[*.cs]\ndotnet_diagnostic.CA1000.severity = error\ncsharp_prefer_braces = true:warning' case_ strong none "$LATEST" $SDK
wait

# What the settings do: rules that Recommended leaves out are errors, and test projects have their exceptions.
CODE=$'namespace App;\n\npublic static class Program\n{\n    public static async System.Threading.Tasks.Task RunAsync()\n    {\n        await System.Threading.Tasks.Task.Delay(System.TimeSpan.Zero, System.TimeProvider.System);\n    }\n}'
case_ all-rules CA2007 "$LATEST" $SDK
case_ test-project none "$LATEST<IsTestProject>true</IsTestProject>" $SDK
CODE=$'using System.IO;\n\nnamespace App;\n\npublic static class Program\n{\n}' case_ style-rules IDE0005 "$LATEST" $SDK
wait

# Hiding warnings in code
P='namespace App; public static class Program { }'
CODE=$'#pragma warning disable CA1000 // Static members\n'"$P" case_ pragma GR0011 "$LATEST" $SDK
CODE=$'#nullable disable\n'"$P" case_ nullable-off GR0011 "$LATEST" $SDK
CODE="${P/public/[System.Diagnostics.CodeAnalysis.SuppressMessage(\"Design\", \"CA1000:A (b)\")] public}" case_ attribute GR0011 "$LATEST" $SDK
wait
CODE="${P/public/[System.Diagnostics.CodeAnalysis.SuppressMessage(\"Design\", \"CA1000\", Justification = \"<Pending>\")] public}" case_ pending GR0011 "$LATEST" $SDK -t:GuardrailsCheck --no-restore
CODE=$'#pragma warning disable CA1000 // Reason: testing.\n#nullable disable // Reason: testing.\n#pragma warning restore CA1000\n'"${P/public/[System.Diagnostics.CodeAnalysis.SuppressMessage(\"Design\", \"CA1000:A (b)\", Justification = \"Testing (this).\")] public}" \
  case_ explained-code none "$LATEST" $SDK -t:GuardrailsCheck --no-restore
CODE=$'#pragma warning disable CA1000 // Reason: testing.\n#pragma warning disable CA1001\n'"$P" case_ partly-explained-code GR0011 "$LATEST" $SDK -t:GuardrailsCheck --no-restore
CODE=$'#pragma warning disable CA1000\n'"$P" case_ no-code-rule none "$LATEST<GuardrailsSuppress>GR0011</GuardrailsSuppress>" $SDK -t:GuardrailsCheck --no-restore
wait

# Strict mode
CODE="$P"
case_ not-strict GR0010 "$LATEST<Features></Features>" $SDK
case_ more-features none "$LATEST<Features>\$(Features);other=1</Features>" $SDK
case_ no-strict-rule none "$LATEST<Features></Features><GuardrailsSuppress>GR0010</GuardrailsSuppress>" $SDK
wait

# Comments
for comment in '// one' '/* one */' '/// <summary>One</summary>' '/** <summary>One</summary> */'; do
  n=$((${n:-0} + 1))
  CODE="${P/ public/$'\n'$comment$'\n'public}" case_ comment-$n GR0012 "$LATEST" $SDK
done
wait
CODE=$'/*\n * Copyright\n */\n'"$P" case_ licence-header GR0012 "$LATEST" $SDK
CODE=$'#pragma warning disable CA1000 // Reason: testing.\n#pragma warning restore CA1000 // Reason: testing.\n'"$P" case_ comment-on-restore GR0012 "$LATEST<GuardrailsSuppress>GR0034</GuardrailsSuppress>" $SDK
CODE=$'#region One // Reason: testing.\n#endregion\n// Reason: testing.\n'"$P" case_ reason-elsewhere GR0012 "$LATEST" $SDK
wait
CODE=$'#pragma warning disable CA1000 // Reason: testing.\n#nullable disable // Reason: testing.\nnamespace App; public static class Program { public static string Link => "https://example.com /* one */"; }' \
  case_ not-comments none "$LATEST<GuardrailsSuppress>GR0034</GuardrailsSuppress>" $SDK
CODE=$'// <auto-generated/>\n// One\n'"$P" case_ generated none "$LATEST" $SDK
CODE=$'// One\n'"$P" case_ no-comment-rule none "$LATEST<GuardrailsSuppress>GR0001; GR0012</GuardrailsSuppress>" $SDK
CODE=$'// One\n'"$P" CONFIG=$'[*.cs]\n# Reason: testing.\ndotnet_diagnostic.GR0012.severity = none' case_ comments-configured none "$LATEST" $SDK
wait

# Cycles of namespaces. type <namespace> <class> <what it uses> writes a type that has a value.
type() { printf 'namespace %s\n{\n    public static class %s\n    {\n        public static int Value => %s;\n    }\n}\n' "$1" "$2" "$3"; }
FOLDERS=$'[*.cs]\n# Reason: testing.\ndotnet_diagnostic.IDE0130.severity = none'
CONFIG="$FOLDERS" CODE="$(type App.A One App.B.Two.Value; echo; type App.B Two App.A.One.Value)" case_ cycle GR0013 "$LATEST<GuardrailsSuppress>GR0030</GuardrailsSuppress>" $SDK
CONFIG="$FOLDERS" CODE="$(type App.A One App.B.Two.Value; echo; type App.B Two App.C.Three.Value; echo; type App.C Three App.A.One.Value)" case_ long-cycle GR0013 "$LATEST<GuardrailsSuppress>GR0030</GuardrailsSuppress>" $SDK
CONFIG="$FOLDERS" CODE="$(type App One App.B.Two.Value; echo; type App.B Two One.Value)" case_ parent-cycle GR0013 "$LATEST<GuardrailsSuppress>GR0030</GuardrailsSuppress>" $SDK
wait
CONFIG="$FOLDERS" CODE="$(type App.A One 'App.B.Two.Value + App.C.Three.Value'; echo; type App.B Two App.C.Three.Value; echo; type App.C Three 'new { Length = 1 }.Length')" case_ no-cycle none "$LATEST<GuardrailsSuppress>GR0030</GuardrailsSuppress>" $SDK
CONFIG="$FOLDERS" CODE="$(type App.A One App.B.Two.Value; echo; type App.B Two App.A.One.Value)" case_ no-cycle-rule none "$LATEST<GuardrailsSuppress>GR0001; GR0013; GR0030</GuardrailsSuppress>" $SDK
CONFIG="$FOLDERS" CODE=$'// One\n'"$(type App.A One App.B.Two.Value; echo; type App.B Two App.A.One.Value)" case_ both-code-rules GR0012,GR0013 "$LATEST<GuardrailsSuppress>GR0030</GuardrailsSuppress>" $SDK
wait

# Roslynator, if it is used. RCS1118 only suggests by default, RCS1079 is off, and tests may use RCS1079.
EXTRA='<ItemGroup><PackageReference Include="Roslynator.Analyzers" Version="4.13.1" PrivateAssets="all" /></ItemGroup>'
CODE=$'namespace App;\n\npublic static class Program\n{\n    public static int Get()\n    {\n        int two = 2;\n        return two * System.Environment.ProcessId;\n    }\n}'
case_ roslynator RCS1118 "$LATEST" $SDK
CODE=$'namespace App;\n\npublic static class Program\n{\n    public static int Get()\n    {\n        throw new System.NotImplementedException();\n    }\n}'
case_ roslynator-optional RCS1079 "$LATEST" $SDK
case_ roslynator-test none "$LATEST<IsTestProject>true</IsTestProject>" $SDK
EXTRA=''
wait

# Guardrails gives a reason for each of its own exceptions.
CODE='namespace App; public static class Program { }'
CONFIG="$(grep -hvE '^(is_global|global_level)' "$ROOT"/src/Guardrails.Build/Sdk/*.globalconfig)" case_ own-exceptions none "$LATEST" $SDK
wait

[ ! -e "$WORK/failed" ]

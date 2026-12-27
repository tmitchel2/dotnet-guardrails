#!/bin/bash
# Tests the rules that keep the design of a repository easy to follow: GR0028 onwards, and that no analyzer can fail unseen.
source "$(dirname "${BASH_SOURCE[0]}")/cases.sh"

# An analyzer that crashes
mkdir crash
cat >crash/Crash.csproj <<'XML'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>netstandard2.0</TargetFramework><LangVersion>latest</LangVersion></PropertyGroup>
  <ItemGroup><PackageReference Include="Microsoft.CodeAnalysis.CSharp" Version="4.8.0" PrivateAssets="all" /></ItemGroup>
</Project>
XML
cat >crash/Crash.cs <<'CS'
using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class Crash : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor s_rule = new DiagnosticDescriptor("XX0001", "Crash", "Crash", "Test", DiagnosticSeverity.Warning, true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(s_rule);

    public override void Initialize(AnalysisContext context) => context.RegisterCompilationAction(_ => throw new InvalidOperationException());
}
CS
dotnet build crash "${FLAGS[@]}" >crash.log 2>&1 || { cat crash.log; exit 1; }

EXTRA='<ItemGroup><Analyzer Include="../crash/bin/Debug/netstandard2.0/Crash.dll" /></ItemGroup>'
case_ crash AD0001 "$LATEST" $SDK
CONFIG=$'[*.cs]\n# Reason: testing.\ndotnet_diagnostic.AD0001.severity = none' case_ crash-explained GR0008 "$LATEST" $SDK
EXTRA=''
case_ crash-allowed GR0007 "$LATEST<NoWarn>\$(NoWarn);AD0001;NU5104</NoWarn><GuardrailsAllowedNoWarn>AD0001;NU5104</GuardrailsAllowedNoWarn>" $SDK
CONFIG=$'[*.cs]\ndotnet_diagnostic.AD0001.severity = error' case_ crash-kept none "$LATEST" $SDK
wait

# The clock. member <code> puts a member in a class.
member() { printf 'using System;\nusing System.Threading;\nusing System.Threading.Tasks;\n\nnamespace App;\n\npublic static class Program\n{\n    public static %s\n}\n' "$1"; }
SOME_USINGS=$'[*.cs]\n# Reason: testing.\ndotnet_diagnostic.IDE0005.severity = none\n# Reason: testing.\ndotnet_diagnostic.CA2000.severity = none'
CONFIG="$SOME_USINGS"
n=0
for use in 'DateTime Get() { return DateTime.UtcNow; }' 'DateTimeOffset Get() { return DateTimeOffset.Now; }' 'Task RunAsync() { return Task.Delay(1); }' \
  'void Run() { Thread.Sleep(1); }' 'long Get() { return System.Diagnostics.Stopwatch.GetTimestamp(); }' 'PeriodicTimer Get() { return new(TimeSpan.Zero); }' \
  'CancellationTokenSource Get() { return new CancellationTokenSource(1); }' 'Task RunAsync(Task<int> task) { return task?.WaitAsync(TimeSpan.Zero) ?? Task.CompletedTask; }' \
  'Action<int> Get() { return Thread.Sleep; }'; do
  n=$((n + 1))
  CODE="$(member "$use")" case_ clock-$n GR0028 "$LATEST" $SDK
  [ $((n % 4)) != 0 ] || wait
done
wait
CODE="$(member 'Task RunAsync(TimeProvider time, Task task, CancellationToken token) { ArgumentNullException.ThrowIfNull(time); ArgumentNullException.ThrowIfNull(task); Console.WriteLine(nameof(DateTime.UtcNow) + time.GetUtcNow() + new DateTime(1) + new CancellationTokenSource().Token); return Task.WhenAll(task.WaitAsync(token), Task.Delay(TimeSpan.Zero, time, token)); }')" \
  case_ clock-passed none "$LATEST" $SDK
CODE="$(member 'DateTime Get() { return DateTime.UtcNow; }')" case_ no-clock-rule none "$LATEST<GuardrailsSuppress>GR0028</GuardrailsSuppress>" $SDK
CODE="$(member 'DateTime Get() { return DateTime.UtcNow; }')" case_ old-clock none '<TargetFramework>netstandard2.0</TargetFramework>' $SDK
CONFIG='' CODE='namespace App; public static class Program { }'
wait

[ ! -e "$WORK/failed" ]

#!/bin/bash
# Tests the rules that keep the design of a repository easy to follow: GR0028 to GR0030, and that no analyzer can fail unseen.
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

# What a repository bans. ban writes BANNED.csv, with the rows in ROWS.
ban() { printf 'api,instead,allowed_in\n%s\n' "$ROWS" >BANNED.csv; }
CONFIG="$SOME_USINGS" SETUP=ban
CODE="$(member 'int Get() { return Math.Abs(-1); }')"
ROWS='M:System.Math.Abs,use the value,' case_ ban-method GR0029 "$LATEST" $SDK
ROWS='M:System.Math.Abs(System.Int32),use the value,' case_ ban-overload GR0029 "$LATEST" $SDK
ROWS='T:System.Math,use the value,' case_ ban-type GR0029 "$LATEST" $SDK
ROWS='N:System,use the value,' case_ ban-namespace GR0029 "$LATEST" $SDK
wait
ROWS=$'M:System.Math.Abs(System.Double),use the value,\nT:System.Random,"use a number, not chance",\nN:Sys,use the value,' case_ ban-others none "$LATEST" $SDK
ROWS='T:System.Math,use the value,Other/**;Prog*.cs' case_ ban-allowed none "$LATEST" $SDK
ROWS='T:System.Math,use the value,Other/**' case_ ban-allowed-elsewhere GR0029 "$LATEST" $SDK
ROWS='T:System.Math,use the value,' case_ no-ban-rule none "$LATEST<GuardrailsSuppress>GR0029</GuardrailsSuppress>" $SDK
wait
ROWS='System.Random,use a number,' case_ ban-bad-id GR0029 "$LATEST" $SDK
ROWS='T:System.Random,,' case_ ban-no-alternative GR0029 "$LATEST" $SDK
ROWS='T:System.Random' case_ ban-bad-row GR0029 "$LATEST" $SDK
CODE="$(member 'object Get() { return new Uri("https://example.com"); }')" ROWS='M:System.Uri.#ctor,use a string,' case_ ban-constructor GR0029 "$LATEST" $SDK
wait
# A row that cannot be read is also GR0029, so check that these are about the code.
for name in ban-method ban-overload ban-type ban-namespace ban-allowed-elsewhere ban-constructor; do
  for mode in submodule package; do
    grep -q 'Program.cs(.*error GR0029: .* is banned' "$WORK/$mode-$name/build.log" || { echo "FAIL  $mode $name is not about the code"; touch "$WORK/failed"; }
  done
done
# One mistake is reported once, although it names both a type and its member.
for mode in submodule package; do
  [ "$(grep -oE 'Program.cs\([0-9,]+\): error GR0029' "$WORK/$mode-ban-type/build.log" | sort -u | wc -l)" -eq 1 ] || { echo "FAIL  $mode ban-type is reported more than once"; touch "$WORK/failed"; }
done
CONFIG='' SETUP=: CODE='namespace App; public static class Program { }'

# Files and types. With SETUP, the file that has CODE gets another name.
CONFIG="$(printf '[*.cs]\n'; printf '# Reason: testing.\ndotnet_diagnostic.%s.severity = none\n' CA1000 CA1711 IDE0022 IDE0055 IDE0130)"
P='public static class Program { }'
CODE="namespace App; $P public enum Colour { None }" case_ two-types GR0030 "$LATEST" $SDK
CODE="namespace App { $P } namespace App.Other { public delegate void Change(); }" case_ two-namespaces GR0030 "$LATEST" $SDK
CODE='namespace App; public sealed record Order(int Price);' case_ other-name GR0030 "$LATEST" $SDK
CODE="namespace App; $P public enum Colour { None }" case_ no-file-rule none "$LATEST<GuardrailsSuppress>GR0030</GuardrailsSuppress>" $SDK
wait
CODE='namespace App; public static class Program { private enum Colour { None } public static int Get() => (int)Colour.None; } public static class Program<T> { }' \
  case_ same-name none "$LATEST" $SDK
CODE="namespace App; ${P/static/static partial}" SETUP='mv Program.cs Program.Main.cs' case_ part none "$LATEST" $SDK
CODE='namespace App; public sealed class Box<T> { public T? Value { get; set; } }' SETUP='mv Program.cs Box{T}.cs' case_ generic none "$LATEST" $SDK
CODE='namespace App; public sealed class Box<T> { public T? Value { get; set; } }' SETUP="mv Program.cs Box'1.cs" case_ generic-number none "$LATEST" $SDK
CODE='System.Console.WriteLine(System.Environment.Version);' case_ no-types none "$LATEST<OutputType>Exe</OutputType>" $SDK
wait
CONFIG='' CODE='namespace App; public static class Program { }'

[ ! -e "$WORK/failed" ]

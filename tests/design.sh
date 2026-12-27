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

[ ! -e "$WORK/failed" ]

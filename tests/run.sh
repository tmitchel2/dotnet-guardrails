#!/bin/bash
# Builds small projects that use guardrails as a submodule and as a package, and checks which rules are reported.
# Runs outside the repository so that global.json does not stop it on a machine with another SDK.
set -euo pipefail
export MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
export NUGET_PACKAGES="$WORK/packages"
FLAGS=(-nodeReuse:false -p:UseSharedCompilation=false)

mkdir -p "$WORK/guardrails" "$WORK/feed"
cp -R "$ROOT/src" "$ROOT/README.md" "$WORK/guardrails/"
cd "$WORK"
dotnet pack guardrails/src/Guardrails.Build/Guardrails.Build.csproj -o feed "${FLAGS[@]}" >pack.log 2>&1 || { cat pack.log; exit 1; }

# case <name> <expected rules, or "none"> <project properties> [build arguments...]
case_() {
  local name=$1 expected=$2 properties=$3; shift 3
  local mode dir import log actual status
  for mode in submodule package; do
    dir="$WORK/$mode-$name"; mkdir "$dir"
    if [ $mode = submodule ]; then
      import='Project="../guardrails/src/Guardrails.Build/Sdk/Sdk.X"'
    else
      import='Project="Sdk.X" Sdk="Guardrails.Build"'
      echo '{ "msbuild-sdks": { "Guardrails.Build": "0.1.0" } }' >"$dir/global.json"
      echo '<configuration><packageSources><add key="local" value="../feed" /></packageSources></configuration>' >"$dir/nuget.config"
    fi
    echo "<Project><Import ${import/Sdk.X/Sdk.props} /></Project>" >"$dir/Directory.Build.props"
    echo "<Project><Import ${import/Sdk.X/Sdk.targets} /></Project>" >"$dir/Directory.Build.targets"
    echo "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup>$properties</PropertyGroup></Project>" >"$dir/App.csproj"
    echo 'namespace App; public static class Program { }' >"$dir/Program.cs"
    (
      log="$dir/build.log"; status=0
      cd "$dir"
      dotnet build "${FLAGS[@]}" "$@" >"$log" 2>&1 || status=$?
      actual=$(grep -oE 'error GR[0-9]{4}' "$log" | grep -v GR0000 | sed 's/error //' | sort -u | paste -sd, - || true)
      # The build must succeed exactly when no rule is expected.
      succeeded=no; [ $status = 0 ] && succeeded=yes
      wanted=no; [ "$expected" = none ] && wanted=yes
      if [ "${actual:-none}" = "$expected" ] && [ $succeeded = $wanted ]; then
        echo "pass  $mode $name"
      else
        echo "FAIL  $mode $name: expected $expected, got ${actual:-none}, exit $status"
        cat "$log"; touch "$WORK/failed"
      fi
    ) &
  done
}

# Accept a release candidate of the SDK, except in the case that tests the SDK rule.
SDK=-p:GuardrailsMinimumSdkVersion=11.0.100
LATEST='<TargetFramework>$(GuardrailsTargetFramework)</TargetFramework>'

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

[ ! -e "$WORK/failed" ]

#!/bin/bash
# Used by the test scripts. Builds small projects that use guardrails as a submodule and as a package, and checks which rules are reported.
# Runs outside the repository so that global.json does not stop it on a machine with another SDK.
set -euo pipefail
export MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
# The real path, as an .editorconfig does not apply to files that are reached through a link.
WORK="$(cd "$(mktemp -d)" && pwd -P)"
# One compiler for all of a script's builds, as starting it takes longer than they do. It has a name of its own, so that it is
# apart from any other build on this machine, and stops with the script.
COMPILER="guardrails-tests-$$"
trap 'pkill -f "pipename:$COMPILER" || true; rm -rf "$WORK"' EXIT
export NUGET_PACKAGES="$WORK/packages"
FLAGS=(-m:1 -nodeReuse:false -p:UseSharedCompilation=true "-p:SharedCompilationId=$COMPILER")

mkdir -p "$WORK/guardrails" "$WORK/feed"
cp -R "$ROOT/src" "$ROOT/README.md" "$WORK/guardrails/"
rm -rf "$WORK"/guardrails/src/*/{bin,obj}
cd "$WORK"
dotnet pack guardrails/src/Guardrails.Build/Guardrails.Build.csproj -o feed "${FLAGS[@]}" >pack.log 2>&1 || { cat pack.log; exit 1; }

# case <name> <expected rules, or "none"> <project properties> [build arguments...]
# CONFIG is the project's .editorconfig, and CODE its source.
CONFIG=''
CODE='namespace App; public static class Program { }'
# EXTRA is added to the project after its properties.
EXTRA=''
# SETUP is run in the project's folder before it is built, to add more files.
SETUP=:
# TARGETS is what the project imports. Without Sdk.targets, it does not import Sdk.props either.
TARGETS=Sdk.targets
case_() {
  local name=$1 expected=$2 properties=$3; shift 3
  local mode dir import log actual status
  for mode in submodule package; do
    dir="$WORK/$mode-$name"; mkdir "$dir"
    if [ $mode = submodule ]; then
      import='Project="../guardrails/src/Guardrails.Build/Sdk/Sdk.X"'
    else
      import='Project="Sdk.X" Sdk="Guardrails.Build"'
      echo '{ "msbuild-sdks": { "Guardrails.Build": "0.6.0" } }' >"$dir/global.json"
      echo '<configuration><packageSources><add key="local" value="../feed" /></packageSources></configuration>' >"$dir/nuget.config"
    fi
    [ $TARGETS != Sdk.targets ] || echo "<Project><Import ${import/Sdk.X/Sdk.props} /></Project>" >"$dir/Directory.Build.props"
    echo "<Project><Import ${import/Sdk.X/$TARGETS} /></Project>" >"$dir/Directory.Build.targets"
    echo "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup>$properties</PropertyGroup>$EXTRA</Project>" >"$dir/App.csproj"
    printf '%s\n' "$CODE" >"$dir/Program.cs"
    printf 'root = true\n\n%s\n' "$CONFIG" >"$dir/.editorconfig"
    (cd "$dir" && $SETUP)
    (
      log="$dir/build.log"; status=0
      cd "$dir"
      dotnet build "${FLAGS[@]}" "$@" >"$log" 2>&1 || status=$?
      actual=$(grep -oE 'error [A-Z]+[0-9]{4}' "$log" | grep -v GR0000 | sed 's/error //' | sort -u | paste -sd, - || true)
      # The build must succeed exactly when no rule is expected.
      succeeded=no; [ $status = 0 ] && succeeded=yes
      wanted=no; [ "$expected" = none ] && wanted=yes
      # Warnings that are not errors would go unnoticed, such as two config files that contradict each other.
      if grep -qE '(^|: )warning ' "$log"; then
        echo "FAIL  $mode $name: there are warnings"
        cat "$log"; touch "$WORK/failed"
      elif [ "${actual:-none}" = "$expected" ] && [ $succeeded = $wanted ]; then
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

# Built once here, so that the projects do not all build it at the same time.
dotnet build guardrails/src/Guardrails.Analyzers/Guardrails.Analyzers.csproj "${FLAGS[@]}" >analyzers.log 2>&1 || { cat analyzers.log; exit 1; }

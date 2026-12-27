#!/bin/bash
# Tests the rules about references between projects: GR0032 and GR0033.
source "$(dirname "${BASH_SOURCE[0]}")/cases.sh"

# App refers to Shop, which refers to Core.
layers() {
  mkdir Shop Core
  echo "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup>$LATEST</PropertyGroup><ItemGroup><ProjectReference Include=\"..\\Core\\Core.csproj\" /></ItemGroup></Project>" >Shop/Shop.csproj
  echo "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup>$LATEST</PropertyGroup></Project>" >Core/Core.csproj
  echo 'namespace Shop; public static class Till { public static int Total => Core.Money.Zero; }' >Shop/Till.cs
  echo 'namespace Core; public static class Money { public static int Zero => 0; }' >Core/Money.cs
}
refer() { printf '<ItemGroup><Compile Remove="Shop/**;Core/**" />'; printf '<ProjectReference Include="%s" />' "$@"; printf '</ItemGroup>'; }
CONFIG="$(printf '[*.cs]\n'; printf '# Reason: testing.\ndotnet_diagnostic.%s.severity = none\n' IDE0130 IDE0022)"
SETUP=layers

EXTRA="$(refer Shop/Shop.csproj)"
CODE='namespace App; public static class Program { public static int Total => Shop.Till.Total; }' case_ direct none "$LATEST" $SDK
CODE='namespace App; public static class Program { public static int Total => Core.Money.Zero; }' case_ indirect CS0103 "$LATEST" $SDK
case_ indirect-allowed GR0032 "$LATEST<DisableTransitiveProjectReferences>false</DisableTransitiveProjectReferences>" $SDK
wait
CODE='namespace App; public static class Program { public static int Total => Core.Money.Zero; }' \
  case_ no-indirect-rule none "$LATEST<DisableTransitiveProjectReferences>false</DisableTransitiveProjectReferences><GuardrailsSuppress>GR0032</GuardrailsSuppress>" $SDK
EXTRA="$(refer Shop/Shop.csproj Core/Core.csproj)" CODE='namespace App; public static class Program { public static int Total => Core.Money.Zero; }' case_ both-direct none "$LATEST" $SDK
wait

[ ! -e "$WORK/failed" ]

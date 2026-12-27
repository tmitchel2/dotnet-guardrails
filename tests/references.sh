#!/bin/bash
# Tests the rules about references between projects: GR0032 and GR0033.
source "$(dirname "${BASH_SOURCE[0]}")/cases.sh"

# App refers to Shop, which refers to Core. LISTED has the rows for App.
LISTED='App,Shop'
layers() {
  [ -z "$LISTED" ] || printf 'project,reference\nShop,Core\n%s\n' "$LISTED" >REFERENCES.csv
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
LISTED=$'App,Shop\nApp,Core' EXTRA="$(refer Shop/Shop.csproj Core/Core.csproj)" CODE='namespace App; public static class Program { public static int Total => Core.Money.Zero; }' case_ both-direct none "$LATEST" $SDK
wait

# References that are listed
CHECK="-t:GuardrailsCheck --no-restore"
CODE='namespace App; public static class Program { }'
LISTED='' case_ no-list GR0033 "$LATEST" $SDK $CHECK
LISTED='Other,Shop' case_ unlisted GR0033 "$LATEST" $SDK $CHECK
LISTED=$'App,Shop\nApp,Core' case_ unused GR0033 "$LATEST" $SDK $CHECK
LISTED='App,Core' case_ unlisted-and-unused GR0033 "$LATEST" $SDK $CHECK
wait
LISTED=$'App,Shop\nApp,Core' case_ unused-several-targets none '<TargetFrameworks>$(GuardrailsTargetFramework);net10.0</TargetFrameworks>' $SDK $CHECK
EXTRA="$(refer '..\\submodule-$(MSBuildProjectName)\\Shop\\Shop.csproj')" case_ windows-path none "$LATEST" $SDK $CHECK
LISTED='' EXTRA='' case_ no-references none "$LATEST" $SDK $CHECK
LISTED='' case_ no-list-rule none "$LATEST<GuardrailsSuppress>GR0033</GuardrailsSuppress>" $SDK $CHECK
wait
grep -q 'add these rows: App,Shop\.' "$WORK/submodule-no-list/build.log" || { echo 'FAIL  no-list does not give the row'; touch "$WORK/failed"; }

[ ! -e "$WORK/failed" ]

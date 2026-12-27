#!/bin/bash
# Makes new projects with dotnet new and applies guardrails as the README says. They must build with almost no changes,
# report each rule that is then broken, and build again once each is fixed as its page says.
source "$(dirname "${BASH_SOURCE[0]}")/cases.sh"

# The templates are the same for both ways of using guardrails.
mkdir template
(
  cd template
  dotnet new console -o App --no-restore
  dotnet new classlib -o Shop --no-restore
  dotnet new classlib -o Core --no-restore
  dotnet new mstest -o App.Tests --no-restore
  dotnet new sln -n Vanilla
  dotnet sln add App Shop Core App.Tests
  dotnet add Shop reference Core
  dotnet add App reference Shop
  dotnet add App.Tests reference Shop
) >template.log 2>&1 || { cat template.log; exit 1; }

apply() {
  local import
  if [ "$1" = submodule ]; then
    cp -R "$WORK/guardrails" .
    import='Project="$(MSBuildThisFileDirectory)guardrails/src/Guardrails.Build/Sdk/Sdk.X"'
  else
    import='Project="Sdk.X" Sdk="Guardrails.Build"'
    echo '{ "msbuild-sdks": { "Guardrails.Build": "0.7.0" } }' >global.json
    echo '<configuration><packageSources><add key="local" value="../feed" /></packageSources></configuration>' >nuget.config
  fi
  echo "<Project><Import ${import/Sdk.X/Sdk.props} /></Project>" >Directory.Build.props
  echo "<Project><Import ${import/Sdk.X/Sdk.targets} /></Project>" >Directory.Build.targets
}

# expect <name> <expected rules, or "none"> builds everything, and checks which rules are reported.
expect() {
  local actual status=0
  dotnet build "${FLAGS[@]}" $SDK >build.log 2>&1 || status=$?
  actual=$(grep -oE 'error [A-Z]+[0-9]{4}' build.log | grep -v GR0000 | sed 's/error //' | sort -u | paste -sd, - || true)
  if [ "${actual:-none}" != "$2" ] || { [ "$2" = none ] && [ $status != 0 ]; } || grep -qE '(^|: )warning ' build.log; then
    echo "FAIL  $MODE vanilla, $1: expected $2, got ${actual:-none}, exit $status"
    cat build.log; touch "$WORK/failed"; return 1
  fi
  echo "pass  $MODE vanilla, $1"
}

works() {
  if dotnet test --no-build "${FLAGS[@]}" >test.log 2>&1 && dotnet App/bin/Debug/net*/App.dll >run.log 2>&1; then
    echo "pass  $MODE vanilla, $1"
  else
    echo "FAIL  $MODE vanilla, $1"
    cat test.log run.log; touch "$WORK/failed"; return 1
  fi
}

# Rules are broken in the order that a build reports them: settings before restore, then what hides warnings in code, which
# is not read until after it, then those that need the compiler.
break_settings() {
  cp App/App.csproj App.csproj.good
  python3 - <<'PY'
path = "App/App.csproj"
text = open(path, encoding="utf-8-sig").read()
text = text.replace("<TargetFramework>net11.0</TargetFramework>", """<TargetFramework>net10.0</TargetFramework>
    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>
    <AnalysisLevel>latest</AnalysisLevel>
    <EnforceCodeStyleInBuild>false</EnforceCodeStyleInBuild>
    <NoWarn>$(NoWarn);CA1000</NoWarn>
    <NuGetAudit>false</NuGetAudit>
    <Features></Features>
    <DisableTransitiveProjectReferences>false</DisableTransitiveProjectReferences>""")
text = text.replace("<Nullable>enable</Nullable>", "<Nullable>disable</Nullable>")
open(path, "w").write(text)
PY
  printf 'root = true\n\n[*.cs]\ndotnet_diagnostic.CA1000.severity = none\n' >.editorconfig
}

fix_settings() {
  mv App.csproj.good App/App.csproj
  printf 'root = true\n\n[*.cs]\ndotnet_diagnostic.CA1000.severity = error\n' >.editorconfig
}

break_hiding() {
  printf '#pragma warning disable CA1000\n#pragma warning disable CA1707 // Reason: easier to read.\nConsole.WriteLine(Environment.Version);\n' >App/Program.cs
}

fix_hiding() {
  echo 'Console.WriteLine(Environment.Version);' >App/Program.cs
}

break_code() {
  printf 'api,instead,allowed_in\nM:System.IO.File.ReadAllText,use File.ReadAllTextAsync,\n' >BANNED.csv
  rm Shop/Class1.cs
  mkdir Shop/Orders Shop/Billing
  cat >Shop/Orders/Order.cs <<'CS'
using Shop.Billing;

namespace Shop.Orders;

public sealed record Order(int Price)
{
    // What the customer pays
    public int Total => Invoice.Shipping + Price;
}

public enum OrderState
{
    None,
    Paid,
}
CS
  cat >Shop/Billing/Invoice.cs <<'CS'
#pragma warning disable CA1000 // Reason: easier to read.
using Shop.Orders;

namespace Shop.Billing;

public static class Invoice
{
    public const int Shipping = 5;

    public static int GetTotal(Order order)
    {
        return order?.Total ?? 0;
    }

    public static bool IsLate(DateTimeOffset due)
    {
        return DateTimeOffset.UtcNow > due;
    }

    public static string Read(string path)
    {
        return File.ReadAllText(path);
    }
}
CS
}

fix_code() {
  cat >Shop/Orders/Order.cs <<'CS'
namespace Shop.Orders;

public sealed record Order(int Price)
{
    public const int Shipping = 5;

    public int WhatTheCustomerPays => Shipping + Price;
}
CS
  cat >Shop/Orders/OrderState.cs <<'CS'
namespace Shop.Orders;

public enum OrderState
{
    None,
    Paid,
}
CS
  cat >Shop/Billing/Invoice.cs <<'CS'
using Shop.Orders;

namespace Shop.Billing;

public static class Invoice
{
    public static int GetTotal(Order order)
    {
        return order?.WhatTheCustomerPays ?? 0;
    }

    public static bool IsLate(DateTimeOffset due, TimeProvider time)
    {
        return time?.GetUtcNow() > due;
    }

    public static Task<string> ReadAsync(string path)
    {
        return File.ReadAllTextAsync(path);
    }
}
CS
  cat >App.Tests/Test1.cs <<'CS'
using Shop.Billing;
using Shop.Orders;

namespace App.Tests;

[TestClass]
public sealed class Test1
{
    [TestMethod]
    public void TotalIncludesShipping()
    {
        Assert.AreEqual(12, Invoice.GetTotal(new Order(7)));
    }
}
CS
}

vanilla() {
  MODE=$1
  cp -R "$WORK/template" "$WORK/vanilla-$MODE"
  cd "$WORK/vanilla-$MODE"
  apply "$MODE"
  expect 'as made' GR0033
  printf 'project,reference\nApp,Shop\nApp.Tests,Shop\nShop,Core\n' >REFERENCES.csv
  expect 'references listed' CA1303
  # CA1303 asks for text that people read to be in resources, and the console template prints a greeting.
  echo 'Console.WriteLine(Environment.Version);' >App/Program.cs
  expect 'without the greeting' none && works 'without the greeting, runs' || return 0
  break_settings
  expect 'settings broken' GR0001,GR0003,GR0004,GR0005,GR0006,GR0007,GR0008,GR0009,GR0010,GR0032
  fix_settings
  expect 'settings fixed' none
  break_hiding
  expect 'warnings hidden' GR0011,GR0031
  fix_hiding
  break_code
  expect 'code broken' GR0012,GR0013,GR0028,GR0029,GR0030,GR0034
  fix_code
  expect 'code fixed' none && works 'code fixed, runs' || return 0
}

vanilla submodule &
vanilla package &
wait

[ ! -e "$WORK/failed" ]

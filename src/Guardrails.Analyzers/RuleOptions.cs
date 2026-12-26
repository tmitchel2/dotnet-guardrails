using System;
using System.Linq;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Guardrails.Analyzers;

internal static class RuleOptions
{
    public static bool IsSuppressed(this AnalyzerConfigOptions options, string rule)
    {
        return options.GetProperty("GuardrailsSuppressedRules").Split(',').Contains(rule, StringComparer.OrdinalIgnoreCase);
    }

    public static string GetRulesDirectory(this AnalyzerConfigOptions options)
    {
        return options.GetProperty("GuardrailsRulesDirectory");
    }

    private static string GetProperty(this AnalyzerConfigOptions options, string name)
    {
        return options.TryGetValue("build_property." + name, out var value) ? value : "";
    }
}

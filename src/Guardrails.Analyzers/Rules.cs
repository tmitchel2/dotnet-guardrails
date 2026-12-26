using Microsoft.CodeAnalysis;

namespace Guardrails.Analyzers;

internal static class Rules
{
    public static DiagnosticDescriptor Create(string id, string title, string problem, string fix, int directoryArgument, bool isEnabledByDefault = true, params string[] tags)
    {
        return new DiagnosticDescriptor(
            id,
            title,
            $"{problem} Fix: {fix} Read {{{directoryArgument}}}{id}.md before editing.",
            "Guardrails",
            DiagnosticSeverity.Warning,
            isEnabledByDefault,
            helpLinkUri: $"https://github.com/tmitchel2/dotnet-guardrails/blob/main/src/Guardrails.Build/rules/{id}.md",
            customTags: tags);
    }
}

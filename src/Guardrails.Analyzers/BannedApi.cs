using System;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Guardrails.Analyzers;

internal sealed class BannedApi(string id, string instead, Area allowedIn)
{
    public string Name { get; } = id.Substring(2);

    public string Instead { get; } = instead.TrimEnd('.');

    public bool IsType { get; } = id[0] == 'T';

    public static bool IsId(string id)
    {
        return id.Length > 2 && id[1] == ':' && "NTMPFE".Contains(id[0]);
    }

    public bool IsAllowedIn(string file)
    {
        return allowedIn.Contains(file);
    }

    public bool Includes(ISymbol symbol)
    {
        return id[0] switch
        {
            'N' => symbol is INamedTypeSymbol && IsIn(symbol.ContainingNamespace?.ToDisplayString()),
            'T' => GetId(symbol) == id || (symbol is not INamedTypeSymbol && GetId(symbol.ContainingType) == id),
            'M' when !id.Contains('(') => GetId(symbol)?.Split('(')[0].Split(["``"], StringSplitOptions.None)[0] == id,
            _ => GetId(symbol) == id,
        };
    }

    private static string? GetId(ISymbol? symbol)
    {
        return symbol?.OriginalDefinition.GetDocumentationCommentId();
    }

    private bool IsIn(string? space)
    {
        return space is not null && (space == Name || space.StartsWith(Name + ".", StringComparison.Ordinal));
    }
}

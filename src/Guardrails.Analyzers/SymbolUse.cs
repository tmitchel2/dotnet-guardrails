using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Guardrails.Analyzers;

internal static class SymbolUse
{
    public static readonly SyntaxKind[] Kinds =
    [
        SyntaxKind.IdentifierName,
        SyntaxKind.GenericName,
        SyntaxKind.ObjectCreationExpression,
        SyntaxKind.ImplicitObjectCreationExpression,
        SyntaxKind.BaseConstructorInitializer,
    ];

    public static ISymbol? Get(SyntaxNodeAnalysisContext context)
    {
        return IsOnlyNamed(context.Node)
            ? null
            : context.SemanticModel.GetSymbolInfo(context.Node, context.CancellationToken).Symbol?.OriginalDefinition;
    }

    private static bool IsOnlyNamed(SyntaxNode node)
    {
        if (node.IsPartOfStructuredTrivia() || node.FirstAncestorOrSelf<UsingDirectiveSyntax>() is not null)
        {
            return true;
        }

        for (var invocation = node.FirstAncestorOrSelf<InvocationExpressionSyntax>(); invocation is not null; invocation = invocation.Parent?.FirstAncestorOrSelf<InvocationExpressionSyntax>())
        {
            if (invocation.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" } && invocation.ArgumentList.Span.Contains(node.Span))
            {
                return true;
            }
        }

        return false;
    }
}

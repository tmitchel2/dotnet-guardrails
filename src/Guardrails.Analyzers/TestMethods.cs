using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Guardrails.Analyzers;

internal static class TestMethods
{
    private static readonly HashSet<string> s_attributes = new(StringComparer.Ordinal)
    {
        "TestMethodAttribute", "FactAttribute", "TestAttribute", "TestCaseAttribute", "TestCaseSourceAttribute",
    };

    public static IEnumerable<IMethodSymbol> Find(Compilation compilation, SyntaxTree tree, string name, CancellationToken cancellation)
    {
        var names = name.Split('.');
        var model = compilation.GetSemanticModel(tree);
        return tree.GetRoot(cancellation)
            .DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .Where(method => method.Identifier.ValueText == names[1] && method.Parent is TypeDeclarationSyntax type && type.Identifier.ValueText == names[0])
            .Select(method => model.GetDeclaredSymbol(method, cancellation))
            .OfType<IMethodSymbol>();
    }

    public static string? GetProblem(IReadOnlyList<IMethodSymbol> methods)
    {
        return methods.Count == 0 ? "does not exist"
            : !methods.Any(IsTest) ? "is not a test"
            : methods.Where(IsTest).All(IsIgnored) ? "is ignored"
            : null;
    }

    private static bool IsTest(IMethodSymbol method)
    {
        return method.GetAttributes().Any(attribute => GetBases(attribute.AttributeClass).Any(type => s_attributes.Contains(type.Name)));
    }

    private static bool IsIgnored(IMethodSymbol method)
    {
        return method.GetAttributes().Concat(method.ContainingType.GetAttributes()).Any(attribute =>
            attribute.AttributeClass?.Name == "IgnoreAttribute"
            || attribute.NamedArguments.Any(argument => argument.Key is "Skip" or "Ignore" && !argument.Value.IsNull));
    }

    private static IEnumerable<INamedTypeSymbol> GetBases(INamedTypeSymbol? type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            yield return current;
        }
    }
}

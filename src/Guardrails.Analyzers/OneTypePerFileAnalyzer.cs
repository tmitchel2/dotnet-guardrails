using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Guardrails.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class OneTypePerFileAnalyzer : DiagnosticAnalyzer
{
    private const string Id = "GR0030";

    private static readonly DiagnosticDescriptor s_rule = Rules.Create(
        Id,
        "Each type has a file with its name",
        "{0} is in {1}.",
        "move it to {2}, or rename it.",
        3);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(s_rule);

    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var options = start.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
            if (!options.IsSuppressed(Id))
            {
                start.RegisterSyntaxTreeAction(tree => Analyze(tree, options.GetRulesDirectory()));
            }
        });
    }

    private static void Analyze(SyntaxTreeAnalysisContext context, string rulesDirectory)
    {
        var file = Path.GetFileName(context.Tree.FilePath);
        var expected = file.Split('.', '{', '`', '\'')[0];
        foreach (var name in GetTypes(context.Tree.GetRoot(context.CancellationToken)).Where(name => name.ValueText != expected))
        {
            context.ReportDiagnostic(Diagnostic.Create(s_rule, name.GetLocation(), name.ValueText, file, name.ValueText + ".cs", rulesDirectory));
        }
    }

    private static IEnumerable<SyntaxToken> GetTypes(SyntaxNode node)
    {
        return node.ChildNodes().SelectMany(child => child switch
        {
            BaseNamespaceDeclarationSyntax space => GetTypes(space),
            BaseTypeDeclarationSyntax type => [type.Identifier],
            DelegateDeclarationSyntax type => [type.Identifier],
            _ => Enumerable.Empty<SyntaxToken>(),
        });
    }
}

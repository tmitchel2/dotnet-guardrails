using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Guardrails.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NoNamespaceCyclesAnalyzer : DiagnosticAnalyzer
{
    private const string Id = "GR0013";
    private const int MaxTypes = 5;

    private static readonly DiagnosticDescriptor s_rule = new(
        Id,
        "Namespaces do not refer to each other in a cycle",
        "Namespaces refer to each other in a cycle: {0}. Fix: remove the {1} from {2} to {3}, which uses {4}. Read {5}GR0013.md before editing.",
        "Guardrails",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        helpLinkUri: "https://github.com/tmitchel2/dotnet-guardrails/blob/main/src/Guardrails.Build/rules/GR0013.md",
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(s_rule);

    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(Start);
    }

    private static void Start(CompilationStartAnalysisContext context)
    {
        var options = context.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
        if (options.IsSuppressed(Id))
        {
            return;
        }

        var references = new ConcurrentBag<Reference>();
        context.RegisterSyntaxNodeAction(
            node => AddReference(node, references),
            SyntaxKind.IdentifierName,
            SyntaxKind.GenericName,
            SyntaxKind.ImplicitObjectCreationExpression);
        context.RegisterCompilationEndAction(end => Report(end, references, options.GetRulesDirectory()));
    }

    private static void AddReference(SyntaxNodeAnalysisContext context, ConcurrentBag<Reference> references)
    {
        if (context.Node.IsPartOfStructuredTrivia() || context.Node.FirstAncestorOrSelf<UsingDirectiveSyntax>() is not null)
        {
            return;
        }

        var from = context.ContainingSymbol as INamespaceSymbol ?? context.ContainingSymbol?.ContainingNamespace;
        var type = GetType(context.SemanticModel.GetSymbolInfo(context.Node, context.CancellationToken).Symbol);
        if (from is null || type?.ContainingNamespace is not { } to || type.IsAnonymousType)
        {
            return;
        }

        var (fromName, toName) = (from.ToDisplayString(), to.ToDisplayString());
        if (fromName != toName)
        {
            references.Add(new Reference(fromName, toName, type.Name, context.Node.GetLocation()));
        }
    }

    private static INamedTypeSymbol? GetType(ISymbol? symbol)
    {
        return symbol switch
        {
            INamedTypeSymbol type => type,
            IMethodSymbol or IPropertySymbol or IFieldSymbol or IEventSymbol => symbol.ContainingType,
            _ => null,
        };
    }

    private static void Report(CompilationAnalysisContext context, ConcurrentBag<Reference> references, string rulesDirectory)
    {
        var links = references
            .GroupBy(reference => (reference.From, reference.To))
            .ToDictionary(link => link.Key, link => link
                .OrderBy(reference => reference.Location.SourceTree?.FilePath, StringComparer.Ordinal)
                .ThenBy(reference => reference.Location.SourceSpan.Start)
                .ToList());

        var graph = new NamespaceGraph();
        foreach (var link in links)
        {
            graph.Add(link.Key.From, link.Key.To, link.Value.Count);
        }

        foreach (var (from, to, cycle) in graph.RemoveCycles())
        {
            var link = links[(from, to)];
            var types = link.Select(reference => reference.Type).Distinct(StringComparer.Ordinal).ToList();
            var names = string.Join(", ", types.Take(MaxTypes)) + (types.Count > MaxTypes ? $" and {types.Count - MaxTypes} more" : "");
            context.ReportDiagnostic(Diagnostic.Create(
                s_rule,
                link[0].Location,
                link.Skip(1).Select(reference => reference.Location),
                string.Join(" -> ", cycle),
                link.Count == 1 ? "reference" : $"{link.Count} references",
                from,
                to,
                names,
                rulesDirectory));
        }
    }

    private sealed class Reference(string from, string to, string type, Location location)
    {
        public string From { get; } = from;

        public string To { get; } = to;

        public string Type { get; } = type;

        public Location Location { get; } = location;
    }
}

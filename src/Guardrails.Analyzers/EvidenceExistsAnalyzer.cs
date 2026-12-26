using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Guardrails.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class EvidenceExistsAnalyzer : DiagnosticAnalyzer
{
    private const string Id = "GR0026";

    private static readonly DiagnosticDescriptor s_rule = Rules.Create(
        Id,
        "Tests named as evidence exist",
        "The evidence for {0} names the test '{1}' in {2}, which {3}.",
        "correct the name in LEDGER.csv, or restore the test.",
        4,
        isEnabledByDefault: true,
        WellKnownDiagnosticTags.CompilationEnd);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(s_rule);

    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationAction(Report);
    }

    private static void Report(CompilationAnalysisContext context)
    {
        var options = context.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
        if (options.IsSuppressed(Id) || VerificationFiles.Load(context.Options, context.CancellationToken) is not { } files)
        {
            return;
        }

        var trees = context.Compilation.SyntaxTrees.ToLookup(files.GetPath, StringComparer.Ordinal);
        foreach (var row in files.Ledger)
        {
            foreach (var evidence in row.Evidence.Where(evidence => evidence.Test.Length > 0 && files.IsInProject(evidence.Path)))
            {
                var methods = trees[evidence.Path].SelectMany(tree => TestMethods.Find(context.Compilation, tree, evidence.Test, context.CancellationToken)).ToList();
                if (TestMethods.GetProblem(methods) is { } problem)
                {
                    context.ReportDiagnostic(Diagnostic.Create(s_rule, row.Location, row.File, evidence.Test, evidence.Path, problem, options.GetRulesDirectory()));
                }
            }
        }
    }
}

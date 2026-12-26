using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Guardrails.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class VerificationLedgerAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor s_files = Create("GR0014", "Verification files can be read", "The verification files cannot be used: {0}.", "correct it.", 1);
    private static readonly DiagnosticDescriptor s_listed = Create("GR0015", "Files in a verified area are in the ledger", "{0} is in the verified area '{1}', but not in LEDGER.csv.", "add it, as Todo if it is not verified yet.", 2);
    private static readonly DiagnosticDescriptor s_once = Create("GR0016", "Files are in the ledger once", "{0} is in LEDGER.csv more than once.", "keep one row.", 1);
    private static readonly DiagnosticDescriptor s_exists = Create("GR0017", "Files in the ledger exist", "{0} is in LEDGER.csv, but not in this project.", "correct the path if it moved, or remove the row if it was deleted.", 1);
    private static readonly DiagnosticDescriptor s_complete = Create("GR0018", "Complete areas have nothing to do", "{0} is Todo, but its area '{1}' is complete.", "verify it, and put it in its target group.", 2);
    private static readonly DiagnosticDescriptor s_generated = Create("GR0020", "Proved files are generated", "{0} is Proved, but is not generated code.", "generate it from its proof, or put it in another group.", 1);
    private static readonly DiagnosticDescriptor s_evidence = Create("GR0021", "Verified files have the evidence that their group needs", "{0} is {1}, but its evidence lacks {2}.", "add the evidence, or make it Todo until there is some.", 3);
    private static readonly DiagnosticDescriptor s_faults = Create("GR0022", "Verified files are tried with faults", "{0} has no fault results.", "put faults in it, and record which are caught.", 1);
    private static readonly DiagnosticDescriptor s_version = Create("GR0023", "Fault results are for the current file", "{0} changed since faults were tried: they are for version {1}, and it is {2}.", "try them again, and record the results.", 3);
    private static readonly DiagnosticDescriptor s_missed = Create("GR0024", "Missed faults have a reason", "{0} has a fault that no test noticed: {1}.", "add a test that notices it, or the reason why none can.", 2);
    private static readonly DiagnosticDescriptor s_baseline = Create("GR0025", "Verification does not get weaker", "{0} was {1} in BASELINE.json, and is {2}.", "put it back. Do not edit the baseline.", 3);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(s_files, s_listed, s_once, s_exists, s_complete, s_generated, s_evidence, s_faults, s_version, s_missed, s_baseline);

    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(Start);
    }

    private static DiagnosticDescriptor Create(string id, string title, string problem, string fix, int directoryArgument)
    {
        return Rules.Create(id, title, problem, fix, directoryArgument, isEnabledByDefault: true, WellKnownDiagnosticTags.CompilationEnd);
    }

    private static void Start(CompilationStartAnalysisContext context)
    {
        if (VerificationFiles.Load(context.Options, context.CancellationToken) is not { } files)
        {
            return;
        }

        var sources = new ConcurrentDictionary<string, SourceFile>(StringComparer.Ordinal);
        context.RegisterSyntaxTreeAction(tree =>
        {
            if (files.GetPath(tree.Tree) is { } path)
            {
                sources[path] = new SourceFile(tree.Tree, tree.IsGeneratedCode);
            }
        });
        context.RegisterCompilationEndAction(end => Report(end, files, sources));
    }

    private static void Report(CompilationAnalysisContext context, VerificationFiles files, ConcurrentDictionary<string, SourceFile> sources)
    {
        var options = context.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
        foreach (var (rule, location, arguments) in GetProblems(files, sources).Where(problem => !options.IsSuppressed(problem.Rule.Id)))
        {
            context.ReportDiagnostic(Diagnostic.Create(rule, location, [.. arguments, options.GetRulesDirectory()]));
        }
    }

    private static IEnumerable<(DiagnosticDescriptor Rule, Location Location, object[] Arguments)> GetProblems(VerificationFiles files, ConcurrentDictionary<string, SourceFile> sources)
    {
        foreach (var problem in files.Problems)
        {
            yield return (s_files, problem.Location, [problem.Text]);
        }

        var rows = files.Ledger.ToLookup(row => row.File, StringComparer.Ordinal);
        foreach (var source in sources.OrderBy(source => source.Key, StringComparer.Ordinal))
        {
            var (file, location) = (source.Key, Location.Create(source.Value.Tree, default));
            if (!rows.Contains(file) && files.Areas.FirstOrDefault(area => area.Contains(file)) is { } area)
            {
                yield return (s_listed, location, [file, area.Name]);
            }

            if (files.Baseline.TryGetValue(file, out var before) && GetWeaker(rows[file].FirstOrDefault(), before) is { } now)
            {
                yield return (s_baseline, rows[file].FirstOrDefault()?.Location ?? location, [file, before, now]);
            }
        }

        foreach (var same in rows.Where(same => files.IsInProject(same.Key)))
        {
            var row = same.First();
            if (same.Skip(1).FirstOrDefault() is { } second)
            {
                yield return (s_once, second.Location, [row.File]);
            }

            if (!sources.TryGetValue(row.File, out var source))
            {
                yield return (s_exists, row.Location, [row.File]);
                continue;
            }

            foreach (var problem in GetProblems(row, source, files, rows))
            {
                yield return problem;
            }
        }
    }

    private static IEnumerable<(DiagnosticDescriptor Rule, Location Location, object[] Arguments)> GetProblems(LedgerRow row, SourceFile source, VerificationFiles files, ILookup<string, LedgerRow> rows)
    {
        if (row.Group == Groups.Todo && files.Areas.Any(area => area.Name == row.Area && area.IsComplete))
        {
            yield return (s_complete, row.Location, [row.File, row.Area]);
        }

        if (row.Group == Groups.Proved && !source.IsGenerated)
        {
            yield return (s_generated, row.Location, [row.File]);
        }

        if (Groups.GetMissingEvidence(row, file => rows[file].FirstOrDefault()) is { } missing)
        {
            yield return (s_evidence, row.Location, [row.File, row.Group, missing]);
        }

        if (!Groups.NeedsFaults(row.Group))
        {
            yield break;
        }

        var faults = files.Faults[row.File].ToList();
        var summary = faults.FirstOrDefault(fault => fault.IsSummary);
        var version = VerificationFiles.GetVersion(source.Tree.GetText());
        if (summary is null || (summary.Result == "0 caught" && faults.Count == 1))
        {
            yield return (s_faults, row.Location, [row.File]);
        }
        else if (faults.FirstOrDefault(fault => fault.Version != version) is { } old)
        {
            yield return (s_version, old.Location, [row.File, old.Version, version]);
        }

        foreach (var fault in faults.Where(fault => !fault.IsSummary && string.IsNullOrWhiteSpace(fault.Reason)))
        {
            yield return (s_missed, fault.Location, [row.File, fault.Fault]);
        }
    }

    private static string? GetWeaker(LedgerRow? row, string before)
    {
        return row is null ? "not in the ledger" : Groups.IsWeaker(row.Group, before) ? row.Group : null;
    }

    private sealed class SourceFile(SyntaxTree tree, bool isGenerated)
    {
        public SyntaxTree Tree { get; } = tree;

        public bool IsGenerated { get; } = isGenerated;
    }
}

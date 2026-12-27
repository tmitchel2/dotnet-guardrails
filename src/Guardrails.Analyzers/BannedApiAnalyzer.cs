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
public sealed class BannedApiAnalyzer : DiagnosticAnalyzer
{
    private const string Id = "GR0029";
    private const string FileName = "BANNED.csv";

    private static readonly string[] s_columns = ["api", "instead", "allowed_in"];

    private static readonly DiagnosticDescriptor s_rule = Rules.Create(Id, "Code does not use what the repository bans", "{0}.", "{1}.", 2);

    private static readonly DiagnosticDescriptor s_file = Rules.Create(
        Id, "Code does not use what the repository bans", FileName + " cannot be used: {0}.", "correct it.", 1, isEnabledByDefault: true, WellKnownDiagnosticTags.CompilationEnd);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(s_rule, s_file);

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
        var file = context.Options.AdditionalFiles.FirstOrDefault(additional => Path.GetFileName(additional.Path) == FileName);
        if (options.IsSuppressed(Id) || file?.GetText(context.CancellationToken) is not { } text)
        {
            return;
        }

        var rules = options.GetRulesDirectory();
        var problems = new List<Problem>();
        var banned = CsvFile.Read(file.Path, text, s_columns, problems).Select(row => Parse(row, problems)).OfType<BannedApi>().ToList();
        context.RegisterCompilationEndAction(end =>
        {
            foreach (var problem in problems)
            {
                end.ReportDiagnostic(Diagnostic.Create(s_file, problem.Location, problem.Text, rules));
            }
        });

        var directory = Path.GetDirectoryName(file.Path).Replace('\\', '/') + "/";
        context.RegisterSyntaxNodeAction(node => Analyze(node, banned, directory, rules), SymbolUse.Kinds);
    }

    private static BannedApi? Parse(CsvRow row, List<Problem> problems)
    {
        var (api, instead) = (row["api"].Trim(), row["instead"].Trim());
        if (!BannedApi.IsId(api))
        {
            problems.Add(new Problem(row.Location, $"'{api}' does not start with N:, T:, M:, P:, F: or E:"));
            return null;
        }

        if (instead.Length == 0)
        {
            problems.Add(new Problem(row.Location, $"it does not say what to do instead of using '{api}'"));
            return null;
        }

        var allowedIn = row["allowed_in"].Split(';').Select(pattern => pattern.Trim()).Where(pattern => pattern.Length > 0);
        return new BannedApi(api, instead, new Area(api, false, allowedIn));
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, List<BannedApi> banned, string directory, string rules)
    {
        if (SymbolUse.Get(context) is not { } symbol)
        {
            return;
        }

        var file = context.Node.SyntaxTree.FilePath.Replace('\\', '/');
        var relative = file.StartsWith(directory, StringComparison.Ordinal) ? file.Substring(directory.Length) : file;
        var original = (symbol as IMethodSymbol)?.ReducedFrom ?? symbol;
        if (banned.Find(api => api.Includes(original) && !api.IsAllowedIn(relative)) is { } match && !(match.IsType && IsNextToItsType(context, original)))
        {
            context.ReportDiagnostic(Diagnostic.Create(s_rule, context.Node.GetLocation(), $"{match.Name} is banned in this repository", match.Instead, rules));
        }
    }

    private static bool IsNextToItsType(SyntaxNodeAnalysisContext context, ISymbol symbol)
    {
        return symbol is not INamedTypeSymbol
            && (context.Node is ObjectCreationExpressionSyntax
                || (context.Node.Parent is MemberAccessExpressionSyntax access
                    && access.Name == context.Node
                    && context.SemanticModel.GetSymbolInfo(access.Expression, context.CancellationToken).Symbol is INamedTypeSymbol));
    }
}

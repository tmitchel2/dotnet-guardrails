using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Guardrails.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ExceptionCountAnalyzer : DiagnosticAnalyzer
{
    private const string Id = "GR0034";
    private const string FileName = "EXCEPTIONS.csv";

    private static readonly string[] s_columns = ["project", "rule", "count"];

    private static readonly DiagnosticDescriptor s_rule = Rules.Create(
        Id, "Exceptions in code are counted", "{0}.", "{1}.", 2, isEnabledByDefault: true, WellKnownDiagnosticTags.CompilationEnd);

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
            if (start.Options.AnalyzerConfigOptionsProvider.GlobalOptions.IsSuppressed(Id))
            {
                return;
            }

            var hidden = new ConcurrentBag<(string Rule, Location Location)>();
            start.RegisterSyntaxTreeAction(tree =>
            {
                foreach (var exception in GetExceptions(tree.Tree.GetRoot(tree.CancellationToken)))
                {
                    hidden.Add(exception);
                }
            });
            start.RegisterCompilationEndAction(end => Report(end, hidden));
        });
    }

    private static IEnumerable<(string Rule, Location Location)> GetExceptions(SyntaxNode root)
    {
        foreach (var node in root.DescendantNodes(descendIntoTrivia: true))
        {
            var rules = node switch
            {
                PragmaWarningDirectiveTriviaSyntax pragma when pragma.DisableOrRestoreKeyword.IsKind(SyntaxKind.DisableKeyword) => GetRules(pragma),
                NullableDirectiveTriviaSyntax nullable when nullable.SettingToken.IsKind(SyntaxKind.DisableKeyword) => ["nullable"],
                AttributeSyntax attribute when IsSuppression(attribute) => [GetRule(attribute)],
                _ => [],
            };
            foreach (var rule in rules)
            {
                yield return (rule, node.GetLocation());
            }
        }
    }

    private static string[] GetRules(PragmaWarningDirectiveTriviaSyntax pragma)
    {
        return pragma.ErrorCodes.Count == 0
            ? ["all"]
            : [.. pragma.ErrorCodes.Select(code => code.ToString().Trim()).Select(code => code.All(char.IsDigit) ? "CS" + code.PadLeft(4, '0') : code)];
    }

    private static bool IsSuppression(AttributeSyntax attribute)
    {
        return attribute.Name.ToString().Split('.', ':').Last()
            is "SuppressMessage" or "SuppressMessageAttribute" or "UnconditionalSuppressMessage" or "UnconditionalSuppressMessageAttribute";
    }

    private static string GetRule(AttributeSyntax attribute)
    {
        var arguments = attribute.ArgumentList?.Arguments.Where(argument => argument.NameEquals is null).ToList() ?? [];
        var rule = arguments.Find(argument => argument.NameColon?.Name.Identifier.ValueText == "checkId") ?? arguments.ElementAtOrDefault(1);
        return rule?.Expression is LiteralExpressionSyntax literal ? literal.Token.ValueText.Split(':')[0].Trim() : rule?.Expression.ToString() ?? "unknown";
    }

    private static void Report(CompilationAnalysisContext context, ConcurrentBag<(string Rule, Location Location)> hidden)
    {
        var options = context.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
        var project = options.GetProperty("GuardrailsProjectName");
        var problems = new List<Problem>();
        var allowed = ReadAllowed(context, project, problems);
        foreach (var problem in problems)
        {
            Add(problem.Location, $"{FileName} cannot be used: {problem.Text}", "correct it");
        }

        var found = hidden.ToLookup(exception => exception.Rule, exception => exception.Location, StringComparer.OrdinalIgnoreCase);
        foreach (var rule in found.Where(_ => problems.Count == 0))
        {
            var (count, limit) = (rule.Count(), allowed.TryGetValue(rule.Key, out var row) ? row.Count : 0);
            if (count > limit)
            {
                var locations = rule.OrderBy(location => location.SourceTree?.FilePath, StringComparer.Ordinal).ThenBy(location => location.SourceSpan.Start).ToList();
                Add(
                    locations[0],
                    $"{project} hides {rule.Key} in {count} places, and {FileName} allows {limit}",
                    $"delete the new one, and fix what it hides. If the user agrees to it, the row is {project},{rule.Key},{count}",
                    locations.Skip(1));
            }
        }

        foreach (var row in allowed.Where(row => found[row.Key].Count() < row.Value.Count))
        {
            var count = found[row.Key].Count();
            Add(
                row.Value.Location,
                $"{project} hides {row.Key} in {count} places, and {FileName} allows {row.Value.Count}",
                count == 0 ? "delete the row" : $"change the row to {project},{row.Key},{count}");
        }

        void Add(Location location, string problem, string fix, IEnumerable<Location>? others = null)
        {
            context.ReportDiagnostic(Diagnostic.Create(s_rule, location, others, problem, fix, options.GetRulesDirectory()));
        }
    }

    private static Dictionary<string, (int Count, Location Location)> ReadAllowed(CompilationAnalysisContext context, string project, List<Problem> problems)
    {
        var allowed = new Dictionary<string, (int Count, Location Location)>(StringComparer.OrdinalIgnoreCase);
        var file = context.Options.AdditionalFiles.FirstOrDefault(additional => Path.GetFileName(additional.Path) == FileName);
        if (file?.GetText(context.CancellationToken) is not { } text)
        {
            return allowed;
        }

        foreach (var row in CsvFile.Read(file.Path, text, s_columns, problems).Where(row => row["project"] == project))
        {
            if (!int.TryParse(row["count"], NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count == 0)
            {
                problems.Add(new Problem(row.Location, $"'{row["count"]}' is not a number above zero"));
            }
            else if (allowed.ContainsKey(row["rule"]))
            {
                problems.Add(new Problem(row.Location, $"{project} has two rows for {row["rule"]}"));
            }
            else
            {
                allowed.Add(row["rule"], (count, row.Location));
            }
        }

        return allowed;
    }
}

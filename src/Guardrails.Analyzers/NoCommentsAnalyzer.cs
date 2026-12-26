using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Guardrails.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NoCommentsAnalyzer : DiagnosticAnalyzer
{
    private const string Id = "GR0012";

    private static readonly DiagnosticDescriptor s_rule = new(
        Id,
        "Code has no comments",
        "Comments are not allowed. Fix: delete it, and let names, types and tests say what it said. Read {0}GR0012.md before editing.",
        "Guardrails",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        helpLinkUri: "https://github.com/tmitchel2/dotnet-guardrails/blob/main/src/Guardrails.Build/rules/GR0012.md");

    private static readonly Regex s_reason = new(@"^//\s*Reason:\s*\w", RegexOptions.CultureInvariant);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(s_rule);

    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new System.ArgumentNullException(nameof(context));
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
        foreach (var trivia in context.Tree.GetRoot(context.CancellationToken).DescendantTrivia(descendIntoTrivia: true))
        {
            if (IsComment(trivia) && !IsReasonForHidingWarning(trivia))
            {
                context.ReportDiagnostic(Diagnostic.Create(s_rule, trivia.GetLocation(), rulesDirectory));
            }
        }
    }

    private static bool IsComment(SyntaxTrivia trivia)
    {
        return trivia.Kind()
            is SyntaxKind.SingleLineCommentTrivia
            or SyntaxKind.MultiLineCommentTrivia
            or SyntaxKind.SingleLineDocumentationCommentTrivia
            or SyntaxKind.MultiLineDocumentationCommentTrivia;
    }

    private static bool IsReasonForHidingWarning(SyntaxTrivia trivia)
    {
        var setting = trivia.Token.Parent?.FirstAncestorOrSelf<DirectiveTriviaSyntax>() switch
        {
            PragmaWarningDirectiveTriviaSyntax pragma => pragma.DisableOrRestoreKeyword,
            NullableDirectiveTriviaSyntax nullable => nullable.SettingToken,
            _ => default,
        };
        return setting.IsKind(SyntaxKind.DisableKeyword) && s_reason.IsMatch(trivia.ToString());
    }
}

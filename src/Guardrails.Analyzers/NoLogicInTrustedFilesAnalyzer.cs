using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Guardrails.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NoLogicInTrustedFilesAnalyzer : DiagnosticAnalyzer
{
    private const string Id = "GR0019";

    private static readonly DiagnosticDescriptor s_rule = Rules.Create(
        Id,
        "Trusted files have no logic",
        "{0} is Trusted, but this decides or computes something: '{1}'.",
        "move it to a file that is verified, or put this file in another group.",
        2);

    private static readonly ImmutableArray<SyntaxKind> s_kinds = ImmutableArray.Create(
    [
        SyntaxKind.IfStatement,
        SyntaxKind.WhileStatement,
        SyntaxKind.DoStatement,
        SyntaxKind.ForStatement,
        SyntaxKind.ForEachStatement,
        SyntaxKind.ForEachVariableStatement,
        SyntaxKind.SwitchStatement,
        SyntaxKind.SwitchExpression,
        SyntaxKind.GotoStatement,
        SyntaxKind.CatchClause,
        SyntaxKind.AwaitExpression,
        SyntaxKind.QueryExpression,
        SyntaxKind.ConditionalExpression,
        SyntaxKind.ConditionalAccessExpression,
        SyntaxKind.IsPatternExpression,
        SyntaxKind.LogicalNotExpression,
        SyntaxKind.BitwiseNotExpression,
        SyntaxKind.UnaryMinusExpression,
        SyntaxKind.PreIncrementExpression,
        SyntaxKind.PreDecrementExpression,
        SyntaxKind.PostIncrementExpression,
        SyntaxKind.PostDecrementExpression,
        SyntaxKind.CastExpression,
        SyntaxKind.InvocationExpression,
        SyntaxKind.AddExpression,
        SyntaxKind.SubtractExpression,
        SyntaxKind.MultiplyExpression,
        SyntaxKind.DivideExpression,
        SyntaxKind.ModuloExpression,
        SyntaxKind.LeftShiftExpression,
        SyntaxKind.RightShiftExpression,
        SyntaxKind.UnsignedRightShiftExpression,
        SyntaxKind.LogicalOrExpression,
        SyntaxKind.LogicalAndExpression,
        SyntaxKind.BitwiseOrExpression,
        SyntaxKind.BitwiseAndExpression,
        SyntaxKind.ExclusiveOrExpression,
        SyntaxKind.EqualsExpression,
        SyntaxKind.NotEqualsExpression,
        SyntaxKind.LessThanExpression,
        SyntaxKind.LessThanOrEqualExpression,
        SyntaxKind.GreaterThanExpression,
        SyntaxKind.GreaterThanOrEqualExpression,
        SyntaxKind.IsExpression,
        SyntaxKind.AsExpression,
        SyntaxKind.CoalesceExpression,
        SyntaxKind.CoalesceAssignmentExpression,
        SyntaxKind.AddAssignmentExpression,
        SyntaxKind.SubtractAssignmentExpression,
        SyntaxKind.MultiplyAssignmentExpression,
        SyntaxKind.DivideAssignmentExpression,
        SyntaxKind.ModuloAssignmentExpression,
        SyntaxKind.AndAssignmentExpression,
        SyntaxKind.OrAssignmentExpression,
        SyntaxKind.ExclusiveOrAssignmentExpression,
        SyntaxKind.LeftShiftAssignmentExpression,
        SyntaxKind.RightShiftAssignmentExpression,
        SyntaxKind.UnsignedRightShiftAssignmentExpression,
    ]);

    private static readonly HashSet<string> s_computingTypes = new(StringComparer.Ordinal)
    {
        "System.Linq.Enumerable",
        "System.Linq.Queryable",
        "System.Linq.ImmutableArrayExtensions",
        "System.Math",
        "System.MathF",
        "System.Array",
        "System.MemoryExtensions",
    };

    private static readonly HashSet<string> s_choosingMethods = new(StringComparer.Ordinal)
    {
        "Contains", "ContainsKey", "TryGetValue", "StartsWith", "EndsWith", "IndexOf", "LastIndexOf", "Substring", "Split", "Trim", "TrimStart", "TrimEnd", "Replace", "Compare", "CompareTo", "Equals",
    };

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(s_rule);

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

    private static void Start(CompilationStartAnalysisContext context)
    {
        var options = context.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
        if (options.IsSuppressed(Id) || VerificationFiles.Load(context.Options, context.CancellationToken) is not { } files)
        {
            return;
        }

        var trusted = new HashSet<string>(files.Ledger.Where(row => row.Group == Groups.Trusted).Select(row => row.File), StringComparer.Ordinal);
        if (trusted.Count > 0)
        {
            context.RegisterSyntaxNodeAction(
                node =>
                {
                    if (files.GetPath(node.Node.SyntaxTree) is { } path && trusted.Contains(path) && IsOutermostLogic(node))
                    {
                        node.ReportDiagnostic(Diagnostic.Create(s_rule, node.Node.GetLocation(), path, GetFirstLine(node.Node), options.GetRulesDirectory()));
                    }
                },
                s_kinds);
        }
    }

    private static bool IsOutermostLogic(SyntaxNodeAnalysisContext context)
    {
        return IsLogic(context.Node, context)
            && !context.Node.Ancestors()
                .TakeWhile(node => node is not (StatementSyntax or MemberDeclarationSyntax))
                .Any(node => s_kinds.Contains(node.Kind()) && IsLogic(node, context));
    }

    private static bool IsLogic(SyntaxNode node, SyntaxNodeAnalysisContext context)
    {
        return node switch
        {
            InvocationExpressionSyntax call => context.SemanticModel.GetSymbolInfo(call, context.CancellationToken).Symbol is IMethodSymbol method && IsLogic(method),
            CastExpressionSyntax cast => !IsConstant(cast, context) && IsNumeric(cast.Type, context) && IsNumeric(cast.Expression, context),
            ExpressionSyntax expression => !IsConstant(expression, context),
            _ => true,
        };
    }

    private static bool IsLogic(IMethodSymbol method)
    {
        return s_computingTypes.Contains(method.ContainingType.ToDisplayString())
            || (s_choosingMethods.Contains(method.Name) && method.ContainingNamespace.ToDisplayString().StartsWith("System", StringComparison.Ordinal));
    }

    private static bool IsConstant(ExpressionSyntax expression, SyntaxNodeAnalysisContext context)
    {
        return context.SemanticModel.GetConstantValue(expression, context.CancellationToken).HasValue;
    }

    private static bool IsNumeric(ExpressionSyntax expression, SyntaxNodeAnalysisContext context)
    {
        return context.SemanticModel.GetTypeInfo(expression, context.CancellationToken).Type?.SpecialType is >= SpecialType.System_Char and <= SpecialType.System_Double;
    }

    private static string GetFirstLine(SyntaxNode node)
    {
        return node.ToString().Split('\n')[0].Trim();
    }
}

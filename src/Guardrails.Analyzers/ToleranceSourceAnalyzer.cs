using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Guardrails.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ToleranceSourceAnalyzer : DiagnosticAnalyzer
{
    private const string Id = "GR0027";

    private static readonly DiagnosticDescriptor s_rule = Rules.Create(
        Id,
        "Tolerances say where they come from",
        "The tolerance '{0}' in the evidence for {1} does not say where it comes from.",
        "use a constant that has [ToleranceSource(\"where it comes from\")].",
        2,
        isEnabledByDefault: false);

    private static readonly HashSet<string> s_parameters = new(["delta", "tolerance", "precision", "epsilon"], StringComparer.OrdinalIgnoreCase);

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
        if (options.IsSuppressed(Id) || VerificationFiles.Load(context.Options, context.CancellationToken) is not { } files)
        {
            return;
        }

        var tests = files.Ledger
            .SelectMany(row => row.Evidence.Where(evidence => evidence.Test.Length > 0).Select(evidence => (Key: (evidence.Path, evidence.Test), row.File)))
            .GroupBy(test => test.Key, test => test.File)
            .ToDictionary(test => test.Key, test => test.First());
        context.RegisterOperationAction(
            operation =>
            {
                if (GetTolerance(operation.Operation) is { } tolerance
                    && files.GetPath(operation.Operation.Syntax.SyntaxTree) is { } path
                    && operation.Operation.Syntax.FirstAncestorOrSelf<MethodDeclarationSyntax>() is { Parent: TypeDeclarationSyntax type } method
                    && tests.TryGetValue((path, $"{type.Identifier.ValueText}.{method.Identifier.ValueText}"), out var file)
                    && !HasSource(tolerance))
                {
                    operation.ReportDiagnostic(Diagnostic.Create(s_rule, tolerance.Syntax.GetLocation(), tolerance.Syntax, file, options.GetRulesDirectory()));
                }
            },
            OperationKind.Argument,
            OperationKind.Binary);
    }

    private static IOperation? GetTolerance(IOperation operation)
    {
        var tolerance = operation switch
        {
            IArgumentOperation { ArgumentKind: ArgumentKind.Explicit, Parameter: { } parameter } argument when s_parameters.Contains(parameter.Name) && IsNumeric(parameter.Type) => argument.Value,
            IArgumentOperation { Parameter: { Name: "upperBound" }, Parent: IInvocationOperation call } bound when IsBoundOnDifference(call) => bound.Value,
            IBinaryOperation { OperatorKind: BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual } less when IsDistance(less.LeftOperand) => less.RightOperand,
            IBinaryOperation { OperatorKind: BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual } greater when IsDistance(greater.RightOperand) => greater.LeftOperand,
            _ => null,
        };
        return tolerance?.ConstantValue is { HasValue: true, Value: 0 or 0.0 or 0.0f } ? null : tolerance;
    }

    private static bool IsBoundOnDifference(IInvocationOperation call)
    {
        return call.TargetMethod.Name is "IsLessThan" or "IsLessThanOrEqualTo"
            && call.Arguments.Any(argument => argument.Parameter?.Name == "value" && IsDistance(argument.Value));
    }

    private static bool IsNumeric(ITypeSymbol type)
    {
        return type.SpecialType is SpecialType.System_Double or SpecialType.System_Single or SpecialType.System_Decimal or SpecialType.System_Int32
            || type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };
    }

    private static bool IsDistance(IOperation operation)
    {
        return operation is IInvocationOperation { TargetMethod: { Name: "Abs", IsStatic: true } };
    }

    private static bool HasSource(IOperation tolerance)
    {
        return tolerance.DescendantsAndSelf().OfType<IFieldReferenceOperation>().Any(reference => reference.Field.GetAttributes().Any(attribute =>
            attribute.AttributeClass?.Name == "ToleranceSourceAttribute"
            && attribute.ConstructorArguments.FirstOrDefault() is { Kind: TypedConstantKind.Primitive, Value: string source }
            && !string.IsNullOrWhiteSpace(source)));
    }
}

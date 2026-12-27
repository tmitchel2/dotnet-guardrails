using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Guardrails.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ClockAnalyzer : DiagnosticAnalyzer
{
    private const string Id = "GR0028";
    private const string PassProvider = "pass a TimeProvider to it";

    private static readonly DiagnosticDescriptor s_rule = Rules.Create(
        Id,
        "Code gets the time from a TimeProvider",
        "{0} uses the computer's clock directly, so no test can control it.",
        "{1}.",
        2);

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
        var hasTimeProvider = context.Compilation.GetTypeByMetadataName("System.TimeProvider") is not null;
        if (options.IsSuppressed(Id) || !hasTimeProvider)
        {
            return;
        }

        context.RegisterSyntaxNodeAction(
            node =>
            {
                if (SymbolUse.Get(node) is { } symbol && GetFix(symbol) is { } fix)
                {
                    node.ReportDiagnostic(Diagnostic.Create(s_rule, node.Node.GetLocation(), GetName(symbol), fix, options.GetRulesDirectory()));
                }
            },
            SymbolUse.Kinds);
    }

    private static string GetName(ISymbol symbol)
    {
        return symbol is IMethodSymbol { MethodKind: MethodKind.Constructor }
            ? $"new {symbol.ContainingType.Name}"
            : $"{symbol.ContainingType.Name}.{symbol.Name}";
    }

    private static string? GetFix(ISymbol symbol)
    {
        var isConstructor = symbol is IMethodSymbol { MethodKind: MethodKind.Constructor };
        return (symbol.ContainingType?.ToDisplayString(), isConstructor ? "new" : symbol.Name) switch
        {
            ("System.DateTime", "Now" or "Today") or ("System.DateTimeOffset", "Now") => "use GetLocalNow() of a TimeProvider that is passed in",
            ("System.DateTime" or "System.DateTimeOffset", "UtcNow") => "use GetUtcNow() of a TimeProvider that is passed in",
            ("System.Environment", "TickCount" or "TickCount64") or ("System.Diagnostics.Stopwatch", "new" or "StartNew" or "GetTimestamp" or "GetElapsedTime")
                => "use GetTimestamp() and GetElapsedTime() of a TimeProvider that is passed in",
            ("System.Threading.Thread", "Sleep") => "await Task.Delay, and pass a TimeProvider to it",
            ("System.Threading.Timer" or "System.Timers.Timer", "new") => "use CreateTimer() of a TimeProvider that is passed in",
            ("System.Threading.Tasks.Task", "Delay") or ("System.Threading.PeriodicTimer", "new") => IsWithoutProvider(symbol) ? PassProvider : null,
            ("System.Threading.Tasks.Task" or "System.Threading.Tasks.Task<TResult>", "WaitAsync") or ("System.Threading.CancellationTokenSource", "new")
                => HasTime(symbol) && IsWithoutProvider(symbol) ? PassProvider : null,
            _ => null,
        };
    }

    private static bool IsWithoutProvider(ISymbol symbol)
    {
        return symbol is IMethodSymbol method && method.Parameters.All(parameter => parameter.Type.Name != "TimeProvider");
    }

    private static bool HasTime(ISymbol symbol)
    {
        return symbol is IMethodSymbol method && method.Parameters.Any(parameter => parameter.Type.Name == "TimeSpan" || parameter.Type.SpecialType == SpecialType.System_Int32);
    }
}

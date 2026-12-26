using Microsoft.CodeAnalysis;

namespace Guardrails.Analyzers;

internal sealed class Problem(Location location, string text)
{
    public Location Location { get; } = location;

    public string Text { get; } = text;
}

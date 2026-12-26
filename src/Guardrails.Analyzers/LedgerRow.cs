using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace Guardrails.Analyzers;

internal sealed class LedgerRow(Location location, string file, string area, string group, string target, IReadOnlyList<Evidence> evidence)
{
    public Location Location { get; } = location;

    public string File { get; } = file;

    public string Area { get; } = area;

    public string Group { get; } = group;

    public string Target { get; } = target;

    public IReadOnlyList<Evidence> Evidence { get; } = evidence;
}

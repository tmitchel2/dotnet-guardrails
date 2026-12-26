using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace Guardrails.Analyzers;

internal sealed class CsvRow(Location location, IReadOnlyDictionary<string, string> values)
{
    public Location Location { get; } = location;

    public string this[string column] => values[column];
}

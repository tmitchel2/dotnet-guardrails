using Microsoft.CodeAnalysis;

namespace Guardrails.Analyzers;

internal sealed class FaultRow(CsvRow row)
{
    public Location Location { get; } = row.Location;

    public string File { get; } = row["file"];

    public string Version { get; } = row["version"];

    public string Fault { get; } = row["fault"];

    public string Result { get; } = row["result"];

    public string Reason { get; } = row["reason"];

    public bool IsSummary => Fault.Length == 0;
}

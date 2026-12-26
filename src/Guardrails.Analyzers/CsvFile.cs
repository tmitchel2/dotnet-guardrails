using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Guardrails.Analyzers;

internal static class CsvFile
{
    public static IEnumerable<CsvRow> Read(string path, SourceText text, string[] columns, ICollection<Problem> problems)
    {
        var isHeader = true;
        foreach (var line in text.Lines)
        {
            var content = line.ToString().TrimEnd('\r');
            if (content.Length == 0)
            {
                continue;
            }

            var location = Location.Create(path, line.Span, text.Lines.GetLinePositionSpan(line.Span));
            var fields = Split(content);
            if (isHeader)
            {
                isHeader = false;
                if (!fields.SequenceEqual(columns, StringComparer.Ordinal))
                {
                    problems.Add(new Problem(location, $"its columns are not '{string.Join(",", columns)}'"));
                    yield break;
                }
            }
            else if (fields.Count != columns.Length)
            {
                problems.Add(new Problem(location, $"the row has {fields.Count} values, not {columns.Length}"));
            }
            else
            {
                yield return new CsvRow(location, columns.Zip(fields, (column, value) => (column, value)).ToDictionary(field => field.column, field => field.value, StringComparer.Ordinal));
            }
        }

        if (isHeader)
        {
            problems.Add(new Problem(Location.Create(path, default, default), $"it does not have the columns '{string.Join(",", columns)}'"));
        }
    }

    private static List<string> Split(string line)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        var isQuoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var isQuote = line[i] == '"';
            if (isQuote && isQuoted && i + 1 < line.Length && line[i + 1] == '"')
            {
                _ = field.Append('"');
                i++;
            }
            else if (isQuote)
            {
                isQuoted = !isQuoted;
            }
            else if (line[i] == ',' && !isQuoted)
            {
                fields.Add(field.ToString());
                _ = field.Clear();
            }
            else
            {
                _ = field.Append(line[i]);
            }
        }

        fields.Add(field.ToString());
        return fields;
    }
}

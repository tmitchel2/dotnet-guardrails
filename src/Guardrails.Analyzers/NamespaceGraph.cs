using System;
using System.Collections.Generic;
using System.Linq;

namespace Guardrails.Analyzers;

internal sealed class NamespaceGraph
{
    private readonly SortedDictionary<string, SortedDictionary<string, int>> _references = new(StringComparer.Ordinal);

    public void Add(string from, string to, int count)
    {
        if (!_references.TryGetValue(from, out var targets))
        {
            targets = new SortedDictionary<string, int>(StringComparer.Ordinal);
            _references.Add(from, targets);
        }

        targets[to] = count;
    }

    public IEnumerable<(string From, string To, IReadOnlyList<string> Cycle)> RemoveCycles()
    {
        foreach (var start in _references.Keys.ToList())
        {
            while (FindShortestCycle(start) is { } cycle)
            {
                var (from, to) = cycle
                    .Zip(cycle.Skip(1), (from, to) => (From: from, To: to))
                    .OrderBy(link => _references[link.From][link.To])
                    .First();
                _ = _references[from].Remove(to);
                yield return (from, to, cycle);
            }
        }
    }

    private List<string>? FindShortestCycle(string start)
    {
        var previous = new Dictionary<string, string>(StringComparer.Ordinal);
        var next = new Queue<string>();
        next.Enqueue(start);
        while (next.Count > 0)
        {
            var from = next.Dequeue();
            if (!_references.TryGetValue(from, out var targets))
            {
                continue;
            }

            foreach (var to in targets.Keys)
            {
                if (to == start)
                {
                    return GetPath(previous, start, from);
                }

                if (!previous.ContainsKey(to))
                {
                    previous.Add(to, from);
                    next.Enqueue(to);
                }
            }
        }

        return null;
    }

    private static List<string> GetPath(Dictionary<string, string> previous, string start, string last)
    {
        var path = new List<string> { start };
        for (var name = last; name != start; name = previous[name])
        {
            path.Add(name);
        }

        path.Add(start);
        path.Reverse();
        return path;
    }
}

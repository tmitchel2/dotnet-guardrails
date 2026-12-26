using System;
using System.Collections.Generic;
using System.Linq;

namespace Guardrails.Analyzers;

internal static class Groups
{
    public const string Proved = "Proved";
    public const string Modelled = "Modelled";
    public const string Certified = "Certified";
    public const string Measured = "Measured";
    public const string Tested = "Tested";
    public const string Trusted = "Trusted";
    public const string Todo = "Todo";

    private static readonly string[] s_measurements = ["exact", "manufactured", "independent", "reference"];

    private static readonly Dictionary<string, int> s_strengths = new(StringComparer.Ordinal)
    {
        [Todo] = 0,
        [Tested] = 1,
        [Measured] = 2,
        [Certified] = 2,
        [Modelled] = 2,
        [Proved] = 3,
    };

    public static bool Exists(string group)
    {
        return group == Trusted || s_strengths.ContainsKey(group);
    }

    public static bool NeedsFaults(string group)
    {
        return group is Modelled or Certified or Measured or Tested;
    }

    public static bool IsWeaker(string group, string than)
    {
        return group != than && Exists(group) && (group == Trusted ? than != Todo : than == Trusted ? group == Todo : s_strengths[group] < s_strengths[than]);
    }

    public static string? GetMissingEvidence(LedgerRow row, Func<string, LedgerRow?> find)
    {
        var kinds = new HashSet<string>(row.Evidence.Select(evidence => evidence.Kind), StringComparer.Ordinal);
        return row.Group switch
        {
            Proved => GetMissing(kinds, "proof"),
            Modelled => GetMissing(kinds, "model", "trace"),
            Certified => GetMissing(kinds, "certificate", "case") ?? GetUnverifiedChecker(row, find),
            Measured when kinds.Intersect(s_measurements, StringComparer.Ordinal).Count() < 2 => $"two different kinds of {string.Join(", ", s_measurements)}",
            Tested => GetMissing(kinds, "case", "property"),
            _ => null,
        };
    }

    private static string? GetMissing(HashSet<string> kinds, params string[] needed)
    {
        var missing = needed.Where(kind => !kinds.Contains(kind)).ToList();
        return missing.Count == 0 ? null : string.Join(" and ", missing);
    }

    private static string? GetUnverifiedChecker(LedgerRow row, Func<string, LedgerRow?> find)
    {
        var checker = row.Evidence
            .Where(evidence => evidence.Kind == "certificate")
            .Select(evidence => evidence.Path)
            .FirstOrDefault(path => path == row.File || find(path) is not { Group: not (Todo or Trusted) });
        return checker is null ? null : $"a checker that is itself verified, which '{checker}' is not";
    }
}

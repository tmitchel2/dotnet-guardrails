using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Guardrails.Analyzers;

internal sealed class Area(string name, bool isComplete, IEnumerable<string> patterns)
{
    private readonly List<Regex> _patterns = [.. patterns.Select(ToRegex)];

    public string Name { get; } = name;

    public bool IsComplete { get; } = isComplete;

    public bool Contains(string file)
    {
        return _patterns.Any(pattern => pattern.IsMatch(file));
    }

    private static Regex ToRegex(string pattern)
    {
        var escaped = Regex.Escape(pattern).Replace(@"\*\*/", "(?:.*/)?").Replace(@"\*\*", ".*").Replace(@"\*", "[^/]*");
        return new Regex($"^{escaped}$", RegexOptions.CultureInvariant);
    }
}

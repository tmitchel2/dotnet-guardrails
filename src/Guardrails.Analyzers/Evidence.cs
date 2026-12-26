using System;
using System.Collections.Generic;
using System.Linq;

namespace Guardrails.Analyzers;

internal sealed class Evidence
{
    private static readonly string[] s_testKinds = ["exact", "manufactured", "independent", "reference", "property", "case", "trace"];
    private static readonly string[] s_fileKinds = ["model", "proof", "certificate"];

    private Evidence(string kind, string path, string test)
    {
        Kind = kind;
        Path = path;
        Test = test;
    }

    public string Kind { get; }

    public string Path { get; }

    public string Test { get; }

    public static IEnumerable<string> Split(string text)
    {
        return text.Split(';').Select(item => item.Trim()).Where(item => item.Length > 0);
    }

    public static Evidence? Parse(string item)
    {
        var colon = item.IndexOf(':');
        if (colon < 0)
        {
            return null;
        }

        var (kind, target) = (item.Substring(0, colon), item.Substring(colon + 1).Split('#'));
        var isTest = s_testKinds.Contains(kind, StringComparer.Ordinal)
            && target.Length == 2
            && target[0].EndsWith(".cs", StringComparison.Ordinal)
            && target[1].Split('.') is { Length: 2 } names
            && names.All(name => name.Length > 0);
        var isFile = s_fileKinds.Contains(kind, StringComparer.Ordinal) && target.Length == 1 && target[0].Length > 0;
        return isTest || isFile ? new Evidence(kind, target[0], isTest ? target[1] : "") : null;
    }
}

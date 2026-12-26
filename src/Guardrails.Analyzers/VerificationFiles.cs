using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Guardrails.Analyzers;

internal sealed class VerificationFiles
{
    private const int VersionLength = 12;

    private static readonly string[] s_areaColumns = ["area", "state", "pattern"];
    private static readonly string[] s_ledgerColumns = ["file", "area", "group", "target", "evidence", "note"];
    private static readonly string[] s_faultColumns = ["file", "version", "evidence_version", "fault", "result", "reason"];
    private static readonly Regex s_baselineFile = new(@"^\s*""(?<file>[^""]+)"":\s*""(?<group>\w+)"",?\s*$", RegexOptions.CultureInvariant | RegexOptions.Multiline);
    private static readonly Regex s_caught = new(@"^[1-9]\d* caught$", RegexOptions.CultureInvariant);

    private readonly string _directory;
    private readonly string _root;
    private readonly string _project;
    private readonly List<Problem> _problems = [];
    private readonly Dictionary<string, SourceText> _texts;

    private VerificationFiles(string directory, string root, string project, IEnumerable<AdditionalText> files, CancellationToken cancellation)
    {
        _directory = directory;
        _root = root;
        _project = project;
        _texts = files
            .Select(file => (Path: Normalize(file.Path), Text: file.GetText(cancellation)))
            .Where(file => file.Text is not null && file.Path.StartsWith(directory, StringComparison.Ordinal))
            .GroupBy(file => file.Path, StringComparer.Ordinal)
            .ToDictionary(file => file.Key, file => file.First().Text!, StringComparer.Ordinal);
        Areas = ReadAreas();
        Ledger = [.. ReadLedger()];
        Faults = Read("FAULTS.csv", s_faultColumns)
            .Select(row => new FaultRow(row))
            .Where(row => IsInProject(row.File))
            .Where(IsValid)
            .ToLookup(row => row.File, StringComparer.Ordinal);
        Baseline = ReadBaseline();
    }

    public IReadOnlyList<Problem> Problems => _problems;

    public IReadOnlyList<Area> Areas { get; }

    public IReadOnlyList<LedgerRow> Ledger { get; }

    public ILookup<string, FaultRow> Faults { get; }

    public IReadOnlyDictionary<string, string> Baseline { get; }

    public static VerificationFiles? Load(AnalyzerOptions options, CancellationToken cancellation)
    {
        var properties = options.AnalyzerConfigOptionsProvider.GlobalOptions;
        var directory = Normalize(properties.GetProperty("GuardrailsVerificationDirectory"));
        return directory.Length == 0
            ? null
            : new VerificationFiles(
                directory,
                Normalize(properties.GetProperty("GuardrailsRepositoryDirectory")),
                Normalize(properties.GetProperty("ProjectDir")),
                options.AdditionalFiles,
                cancellation);
    }

    public static string GetVersion(SourceText text)
    {
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString().Replace("\r\n", "\n")));
        return string.Concat(hash.Select(part => part.ToString("x2", System.Globalization.CultureInfo.InvariantCulture))).Substring(0, VersionLength);
    }

    public string? GetPath(SyntaxTree tree)
    {
        var path = Normalize(tree.FilePath);
        return _root.Length > 0 && path.StartsWith(_root, StringComparison.Ordinal) && !path.Contains("/obj/")
            ? path.Substring(_root.Length)
            : null;
    }

    public bool IsInProject(string file)
    {
        return (_root + file).StartsWith(_project, StringComparison.Ordinal);
    }

    private static string Normalize(string path)
    {
        return path.Replace('\\', '/');
    }

    private IEnumerable<CsvRow> Read(string name, string[] columns)
    {
        return _texts.TryGetValue(_directory + name, out var text)
            ? CsvFile.Read(_directory + name, text, columns, _problems)
            : AddMissing(name);
    }

    private IEnumerable<CsvRow> AddMissing(string name)
    {
        _problems.Add(new Problem(Location.None, $"{_directory}{name} does not exist"));
        return [];
    }

    private List<Area> ReadAreas()
    {
        if (_root.Length == 0)
        {
            _problems.Add(new Problem(Location.None, "GuardrailsRepositoryDirectory is not set"));
        }

        var areas = new List<Area>();
        foreach (var rows in Read("AREAS.csv", s_areaColumns).GroupBy(row => row["area"], StringComparer.Ordinal))
        {
            var states = rows.Select(row => row["state"]).Distinct(StringComparer.Ordinal).ToList();
            if (states.Count > 1 || states[0] is not ("in-progress" or "complete"))
            {
                _problems.Add(new Problem(rows.First().Location, $"the state of area '{rows.Key}' is '{string.Join("' and '", states)}', not 'in-progress' or 'complete'"));
            }

            areas.Add(new Area(rows.Key, states.Contains("complete", StringComparer.Ordinal), rows.Select(row => row["pattern"])));
        }

        return areas;
    }

    private IEnumerable<LedgerRow> ReadLedger()
    {
        foreach (var row in Read("LEDGER.csv", s_ledgerColumns).ToList())
        {
            var items = Evidence.Split(row["evidence"]).Select(item => (Item: item, Value: Evidence.Parse(item))).ToList();
            var ledgerRow = new LedgerRow(row.Location, row["file"], row["area"], row["group"], row["target"], [.. items.Select(item => item.Value).OfType<Evidence>()]);
            if (GetProblem(ledgerRow) is { } problem)
            {
                AddInProject(ledgerRow, problem);
            }

            foreach (var item in items.Where(item => item.Value is null))
            {
                AddInProject(ledgerRow, $"'{item.Item}' is not evidence, such as 'case:Path/FileTests.cs#Class.Method' or 'model:Path/File.tla'");
            }

            yield return ledgerRow;
        }
    }

    private string? GetProblem(LedgerRow row)
    {
        var isTodo = row.Group == Groups.Todo;
        return !Groups.Exists(row.Group) ? $"'{row.Group}' is not a group"
            : isTodo && (!Groups.Exists(row.Target) || row.Target == Groups.Todo) ? $"{row.File} is Todo, so its target must be the group it is to be in"
            : !isTodo && row.Target.Length > 0 ? $"{row.File} is not Todo, so it has no target"
            : Areas.Count > 0 && Areas.FirstOrDefault(area => area.Name == row.Area)?.Contains(row.File) != true ? $"{row.File} is not in area '{row.Area}'"
            : null;
    }

    private void AddInProject(LedgerRow row, string problem)
    {
        if (IsInProject(row.File))
        {
            _problems.Add(new Problem(row.Location, problem));
        }
    }

    private bool IsValid(FaultRow row)
    {
        var isValid = row.IsSummary ? s_caught.IsMatch(row.Result) || row.Result == "0 caught" : row.Result == "missed";
        if (!isValid)
        {
            _problems.Add(new Problem(row.Location, $"the result '{row.Result}' is not '<number> caught' without a fault, or 'missed' with one"));
        }

        return isValid;
    }

    private Dictionary<string, string> ReadBaseline()
    {
        const string name = "BASELINE.json";
        if (!_texts.TryGetValue(_directory + name, out var text))
        {
            _ = AddMissing(name);
            return [];
        }

        var files = s_baselineFile.Matches(text.ToString()).Cast<Match>().ToList();
        if (!text.ToString().Contains("\"files\"") || files.Any(file => !Groups.Exists(file.Groups["group"].Value)))
        {
            _problems.Add(new Problem(Location.Create(_directory + name, default, default), "it was not written by check-verification.py"));
            return [];
        }

        return files.ToDictionary(file => file.Groups["file"].Value, file => file.Groups["group"].Value, StringComparer.Ordinal);
    }
}

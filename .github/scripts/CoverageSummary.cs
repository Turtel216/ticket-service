// Summarises the Cobertura reports coverlet wrote for each test project and enforces line-coverage gates
// per assembly. Each test project reports on the production assemblies it
// loaded, so a line counts as covered when any test project ran it.
//
// Usage: dotnet run .github/scripts/CoverageSummary.cs -- <results-directory> [<assembly>=<minimum line %> ...]
//
// Prints a Markdown table, appends it to the GitHub job summary when there is one, and exits with 1 when
// an assembly is below its gate or missing from every report, so a renamed assembly cannot pass unseen.

using System.Globalization;
using System.Xml.Linq;

if (args is not [var resultsDirectory, .. var gateArgs])
{
    return Usage();
}

var gates = gateArgs.Select(Gate.Parse).ToList();
if (gates.Contains(null))
{
    return Usage();
}

var reports = Directory.Exists(resultsDirectory)
    ? Directory.GetFiles(resultsDirectory, "coverage.cobertura.*.xml", SearchOption.AllDirectories)
    : [];
if (reports.Length == 0)
{
    Console.Error.WriteLine($"::error title=Coverage::No Cobertura reports under '{resultsDirectory}'.");
    return 1;
}

var assemblies = reports
    .Select(static path => XDocument.Load(path))
    .SelectMany(static report => Lines(report))
    .GroupBy(static line => (line.Assembly, line.File, line.Number))
    .Select(static runs => (runs.Key.Assembly, Hit: runs.Any(static line => line.Hit)))
    .GroupBy(static line => line.Assembly, static line => line.Hit)
    .Select(static lines => new AssemblyCoverage(lines.Key, lines.Count(static hit => hit), lines.Count()))
    .OrderBy(static assembly => assembly.Name, StringComparer.Ordinal)
    .ToList();

var verdicts = gates
    .OfType<Gate>()
    .Select(gate => new Verdict(gate, assemblies.SingleOrDefault(assembly => assembly.Name == gate.Assembly)))
    .ToList();

var summary = Summary.Markdown(assemblies, verdicts);
Console.WriteLine(summary);
if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } stepSummary)
{
    File.AppendAllText(stepSummary, summary + Environment.NewLine);
}

var failures = verdicts.Where(static verdict => !verdict.Passed).ToList();
failures.ForEach(static verdict => Console.Error.WriteLine($"::error title=Coverage::{verdict.Failure}"));
return failures.Count == 0 ? 0 : 1;

// A class's file name is relative to one of the report's source roots, and coverlet picks the root per
// report (the common prefix of what it instrumented), so names are resolved to full paths before merging.
static IEnumerable<CoveredLine> Lines(XDocument report)
{
    var sources = report.Descendants("source").Select(static source => (string)source).ToList();
    return report.Descendants("package").SelectMany(package => package.Descendants("class").SelectMany(@class =>
    {
        var file = Resolve(sources, (string)@class.Attribute("filename")!);
        return @class.Elements("lines").Elements("line").Select(line => new CoveredLine(
            Assembly: (string)package.Attribute("name")!,
            File: file,
            Number: (int)line.Attribute("number")!,
            Hit: (long)line.Attribute("hits")! > 0));
    }));
}

static string Resolve(IReadOnlyList<string> sources, string fileName) =>
    Path.GetFullPath(sources.Select(source => Path.Join(source, fileName)).FirstOrDefault(File.Exists) ?? fileName);

static int Usage()
{
    Console.Error.WriteLine("Usage: CoverageSummary <results-directory> [<assembly>=<minimum line %> ...]");
    return 2;
}

internal sealed record CoveredLine(string Assembly, string File, int Number, bool Hit);

internal sealed record AssemblyCoverage(string Name, int Covered, int Total)
{
    public decimal Percent => Total == 0 ? 100m : 100m * Covered / Total;

    public bool Meets(decimal minimum) => Percent >= minimum;
}

internal sealed record Gate(string Assembly, decimal Minimum)
{
    public static Gate? Parse(string arg) =>
        arg.Split('=') is [var assembly, var minimum]
            && assembly.Length > 0
            && decimal.TryParse(minimum, NumberStyles.Number, CultureInfo.InvariantCulture, out var percent)
            && percent is >= 0 and <= 100
            ? new Gate(assembly, percent)
            : null;
}

internal sealed record Verdict(Gate Gate, AssemblyCoverage? Coverage)
{
    public bool Passed => Coverage?.Meets(Gate.Minimum) ?? false;

    public string Failure => Coverage switch
    {
        null => $"{Gate.Assembly} is gated at {Summary.Percent(Gate.Minimum)} but appears in no coverage report.",
        var coverage => $"{Gate.Assembly} line coverage is {Summary.Percent(coverage.Percent)}, below its gate of {Summary.Percent(Gate.Minimum)}.",
    };
}

internal static class Summary
{
    public static string Markdown(IReadOnlyList<AssemblyCoverage> assemblies, IReadOnlyList<Verdict> verdicts) =>
        string.Join(Environment.NewLine,
        [
            "### Line coverage",
            "",
            "| Assembly | Lines covered | Line coverage | Gate |",
            "| --- | ---: | ---: | --- |",
            .. assemblies.Select(assembly => Row(assembly, verdicts.SingleOrDefault(verdict => verdict.Coverage == assembly))),
            .. verdicts.Where(static verdict => verdict.Coverage is null).Select(static verdict =>
                $"| {verdict.Gate.Assembly} | none | none | {GateCell(verdict)} |"),
        ]);

    public static string Percent(decimal value) => string.Create(CultureInfo.InvariantCulture, $"{value:0.0} %");

    private static string Row(AssemblyCoverage assembly, Verdict? verdict) =>
        string.Create(CultureInfo.InvariantCulture,
            $"| {assembly.Name} | {assembly.Covered} / {assembly.Total} | {Percent(assembly.Percent)} | {(verdict is null ? "reported only" : GateCell(verdict))} |");

    private static string GateCell(Verdict verdict) =>
        $"{(verdict.Passed ? "✅" : "❌")} at least {Percent(verdict.Gate.Minimum)}";
}

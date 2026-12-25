using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cade.Application.Night;
using Cade.Domain;
using Cade.Domain.Reviews;

namespace Cade.Adapters.Local.Runs;

internal static class FindingLines
{
    public const int MaxLines = 50;

    private const string NoFinding = "it is not one JSON object with a text and an optional path, evidence and category";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <summary>
    /// A line that breaks a rule is a problem and never an exception, because an agent wrote the text, and the other lines count.
    /// A cut text ends inside a line, which is dropped.
    /// <see cref="MaxLines"/> counts the lines that are not blank, bad ones included.
    /// </summary>
    public static FindingsFile Parse(string text, bool cut)
    {
        var all = text.Split('\n');
        var written = (cut ? all[..^1] : all)
            .Select((line, index) => (Number: index + 1, Text: line))
            .Where(line => !string.IsNullOrWhiteSpace(line.Text))
            .ToList();

        var findings = new List<FindingLine>();
        var problems = new List<string>();
        foreach (var line in written.Take(MaxLines))
        {
            if (TryRead(line.Text, out var finding, out var problem))
            {
                findings.Add(finding);
            }
            else
            {
                problems.Add(ProblemOf(line.Number, problem));
            }
        }

        if (written.Count > MaxLines)
        {
            problems.Add(ProblemOf(
                written[MaxLines].Number, $"CADE reads {MaxLines} lines and left out this one and every line after it"));
        }

        return new FindingsFile(findings, problems, cut);
    }

    private static string ProblemOf(int number, string reason) =>
        string.Create(CultureInfo.InvariantCulture, $"line {number}: {reason}");

    private static bool TryRead(
        string line, [NotNullWhen(true)] out FindingLine? finding, [NotNullWhen(false)] out string? problem)
    {
        finding = null;
        if (Deserialize(line) is not { } dto)
        {
            problem = NoFinding;
            return false;
        }

        var read = new FindingLine(
            Text: dto.Text.Trim(),
            Path: dto.Path?.Trim(),
            Evidence: dto.Evidence?.Trim() is { Length: > 0 } evidence ? evidence : null,
            Category: dto.Category?.Trim());
        problem = RuleBrokenBy(read);
        if (problem is not null)
        {
            return false;
        }

        finding = read;
        return true;
    }

    /// <summary>
    /// The catch of JsonException also covers an escaped lone surrogate.
    /// GetString throws InvalidOperationException for it, and the serializer rethrows that as JsonException.
    /// </summary>
    private static LineDto? Deserialize(string line)
    {
        try
        {
            return JsonSerializer.Deserialize<LineDto>(line, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? RuleBrokenBy(FindingLine line)
    {
        const int Max = ReviewVerdict.MaxTextLength;
        if (line.Text.Length is 0 or > Max)
        {
            return $"the text must have 1 to {Max} characters";
        }

        if (line.Path is { Length: 0 or > Max })
        {
            return $"the path must have 1 to {Max} characters";
        }

        if (line.Evidence is { Length: > Max })
        {
            return $"the evidence must have at most {Max} characters";
        }

        return line.Category is { } category && (category.Length > Max || !Slug.Follows(category))
            ? $"the category must be lowercase words joined by '-' with at most {Max} characters"
            : null;
    }

    private sealed record LineDto(string Text, string? Path = null, string? Evidence = null, string? Category = null);
}

using Cade.Domain.Errors;

namespace Cade.Application.Verification.Changes;

public sealed record PathGlob
{
    private PathGlob(string value) => Value = value;

    public string Value { get; }

    public static PathGlob Parse(string value)
    {
        var rule = RuleBrokenBy(value);
        return rule is null
            ? new PathGlob(value)
            : throw new InvalidInputException($"Path pattern '{value}' is invalid, {rule}.");
    }

    public bool Matches(string path) => MatchSegments(Value.Split('/'), 0, path.Split('/'), 0);

    public override string ToString() => Value;

    private static string? RuleBrokenBy(string value)
    {
        if (value.Length == 0)
        {
            return "it is empty";
        }

        if (value[0] == '/')
        {
            return "it must not start with '/'";
        }

        if (value.Contains('\\'))
        {
            return "it must not contain '\\'";
        }

        foreach (var segment in value.Split('/'))
        {
            if (segment.Length == 0)
            {
                return "it must not hold an empty segment";
            }

            if (segment is "." or "..")
            {
                return $"it must not hold a '{segment}' segment";
            }

            if (segment != "**" && segment.Contains("**", StringComparison.Ordinal))
            {
                return "'**' must be a whole segment";
            }
        }

        return null;
    }

    private static bool MatchSegments(string[] pattern, int patternIndex, string[] path, int pathIndex)
    {
        if (patternIndex == pattern.Length)
        {
            return pathIndex == path.Length;
        }

        if (pattern[patternIndex] == "**")
        {
            for (var next = pathIndex; next <= path.Length; next++)
            {
                if (MatchSegments(pattern, patternIndex + 1, path, next))
                {
                    return true;
                }
            }

            return false;
        }

        var matchesHere = pathIndex < path.Length && MatchSegment(pattern[patternIndex], path[pathIndex]);

        return matchesHere && MatchSegments(pattern, patternIndex + 1, path, pathIndex + 1);
    }

    /// <summary>
    /// Only the last star is retried on a mismatch.
    /// A later star can take any text an earlier one could have taken, so retrying an earlier star finds no new match.
    /// The work stays within pattern length times text length instead of growing exponentially.
    /// </summary>
    private static bool MatchSegment(string pattern, string text)
    {
        var patternIndex = 0;
        var textIndex = 0;
        var starIndex = -1;
        var starText = 0;

        while (textIndex < text.Length)
        {
            if (patternIndex < pattern.Length && pattern[patternIndex] == '*')
            {
                starIndex = patternIndex++;
                starText = textIndex;
            }
            else if (patternIndex < pattern.Length && (pattern[patternIndex] == '?' || pattern[patternIndex] == text[textIndex]))
            {
                patternIndex++;
                textIndex++;
            }
            else if (starIndex >= 0)
            {
                patternIndex = starIndex + 1;
                textIndex = ++starText;
            }
            else
            {
                return false;
            }
        }

        while (patternIndex < pattern.Length && pattern[patternIndex] == '*')
        {
            patternIndex++;
        }

        return patternIndex == pattern.Length;
    }
}

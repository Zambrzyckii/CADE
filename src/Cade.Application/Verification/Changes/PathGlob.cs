using Cade.Domain.Errors;

namespace Cade.Application.Verification.Changes;

public sealed record PathGlob
{
    private PathGlob(string pattern) => Pattern = pattern;

    public string Pattern { get; }

    public static PathGlob Parse(string pattern)
    {
        var rule = RuleBrokenBy(pattern);
        return rule is null
            ? new PathGlob(pattern)
            : throw new InvalidInputException($"Path pattern '{pattern}' is invalid, {rule}.");
    }

    public bool Matches(string path) => MatchSegments(Pattern.Split('/'), 0, path.Split('/'), 0);

    public override string ToString() => Pattern;

    private static string? RuleBrokenBy(string pattern)
    {
        if (pattern.Length == 0)
        {
            return "it is empty";
        }

        if (pattern[0] == '/')
        {
            return "it must not start with '/'";
        }

        if (pattern.Contains('\\'))
        {
            return "it must not contain '\\'";
        }

        foreach (var segment in pattern.Split('/'))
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

        return pathIndex < path.Length
            && MatchSegment(pattern[patternIndex], path[pathIndex])
            && MatchSegments(pattern, patternIndex + 1, path, pathIndex + 1);
    }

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

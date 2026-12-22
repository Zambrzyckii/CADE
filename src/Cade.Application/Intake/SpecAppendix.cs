using System.Globalization;

namespace Cade.Application.Intake;

public static class SpecAppendix
{
    // Each result starts with a blank line and a "## " heading, and every line of owner or agent text follows as "> " and
    // the line, so no line of it can open a section of the task spec.
    public static string ForAnswer(string question, string answer, long commentId) =>
        Section("Question from the agent", question, null) + Section("Answer from the owner", answer, commentId);

    public static string ForRetry(string hint, long commentId) =>
        hint.Length == 0 ? "" : Section("Retry hint from the owner", hint, commentId);

    public static string ForFix(string request, long commentId) =>
        Section("Changes requested by the owner", request, commentId);

    public static string ForReject(string reason, long commentId) =>
        Section("Split rejected by the owner", reason, commentId);

    // Every line starts with "> ", so no line can open a section of a task spec.
    internal static string Quoted(string text) =>
        string.Join('\n', text.ReplaceLineEndings("\n").Split('\n').Select(line => $"> {line}"));

    private static string Section(string title, string text, long? commentId)
    {
        var heading = commentId is { } id ? $"{title} (comment {id.ToString(CultureInfo.InvariantCulture)})" : title;
        return $"\n## {heading}\n{Quoted(text)}\n";
    }
}

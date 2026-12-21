using System.Globalization;
using System.Text;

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

    private static string Section(string title, string text, long? commentId)
    {
        var heading = commentId is { } id ? $"{title} (comment {id.ToString(CultureInfo.InvariantCulture)})" : title;
        var builder = new StringBuilder().Append("\n## ").Append(heading).Append('\n');
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            builder.Append("> ").Append(line).Append('\n');
        }

        return builder.ToString();
    }
}

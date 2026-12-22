using System.Globalization;
using System.Text;
using Cade.Application.Outbox;
using Cade.Domain.Planning;
using Cade.Domain.Tasks;

namespace Cade.Application.Intake;

public static class SplitComment
{
    private const string BlockSeparator = "\n\n";

    private const string CutLine =
        "The proposal was cut here. The full split is recorded and /approve opens every child.";

    // The purpose of the proposal and of its label.
    public static readonly OutboxPurpose Purpose = OutboxPurpose.For("split");

    // GitHub drops <reason> as an unknown tag outside a code span.
    private static readonly string Closing =
        $"Reply {CommentText.InlineCode("/approve")} to open these issues with the label agent, or "
        + $"{CommentText.InlineCode("/reject <reason>")} to have CADE plan again. "
        + "A second /reject stops the epic and asks you to write the issues.";

    // The outbox claim recognizes a failed proposal by this key.
    public static string KeyOf(TaskKey epic, int attempt) =>
        OutboxKeys.For(epic, attempt, OutboxActionType.PostComment, Purpose);

    // Titles and bodies are planner text, so a title stands in a code span and a body inside a fence. A cut keeps whole
    // children only, so no fence is left open.
    public static string For(SplitProposal proposal)
    {
        var children = proposal.Children.Select((child, index) => Child(child, index + 1)).ToList();
        return CommentBudget.Fit(room => Build(children, room));
    }

    // Posted in place of the proposal when the comment with the proposal would be refused. The reason never holds it.
    public static string Withheld(string reason) =>
        $"CADE proposes to split this epic.{BlockSeparator}The proposal could not be shown, {reason}.{BlockSeparator}{Closing}";

    private static string Child(SplitChild child, int position)
    {
        var lines = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture, $"### {position}. {CommentText.InlineCode(child.Body.Title.Value)}"),
        };
        lines.AddRange(child.DependsOn.Select(dependency =>
            string.Create(CultureInfo.InvariantCulture, $"Depends on child {dependency}")));
        var body = CommentText.Fenced(child.Body.Render(null, null, []).TrimEnd('\n'), "markdown");
        return string.Join('\n', lines) + BlockSeparator + body;
    }

    private static string Build(List<string> children, int room)
    {
        var blocks = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture, $"CADE proposes to split this epic into {children.Count} issues."),
        };
        var used = 0;
        foreach (var child in children)
        {
            used += Encoding.UTF8.GetByteCount(child) + BlockSeparator.Length;
            if (used > room)
            {
                blocks.Add(CutLine);
                break;
            }

            blocks.Add(child);
        }

        blocks.Add(Closing);
        return string.Join(BlockSeparator, blocks);
    }
}

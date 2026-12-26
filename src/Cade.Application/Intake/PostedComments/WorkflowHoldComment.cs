using Cade.Application.Verification.Changes;

namespace Cade.Application.Intake.PostedComments;

public static class WorkflowHoldComment
{
    private const string Opening =
        "CADE held this change back, because it changes GitHub Actions workflows, which CADE never pushes.";
    private const string Summary = "Patch of the workflow files";
    private const string Closing = "Close this issue to drop the task. To make the change, commit it yourself.";

    public static string For(IReadOnlyList<FileChange> held)
    {
        var patch = string.Join('\n', held.Select(change => change.Patch.TrimEnd('\n')));
        return CommentBudget.Fit(room => Build(CommentText.Cut(patch, room)));
    }

    /// <summary>reason must never hold the patch.</summary>
    public static string Withheld(string reason) => $"{Opening}\n\nThe patch could not be shown, {reason}.\n\n{Closing}";

    private static string Build(string patch) =>
        $"{Opening}\n\n<details>\n<summary>{Summary}</summary>\n\n{CommentText.Fenced(patch, "diff")}\n\n</details>\n\n{Closing}";
}

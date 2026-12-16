using System.Text;
using Cade.Application.Verification.Changes;

namespace Cade.Application.Intake;

public static class WorkflowHoldComment
{
    private const int MinimumRoom = 64;
    private const string Opening = "CADE held this change back, because it changes GitHub Actions workflows, which CADE never pushes.";
    private const string Summary = "Patch of the workflow files";
    private const string Closing = "Close this issue to drop the task. To make the change, commit it yourself.";

    // The patches are agent text with paths in them, so they stand only inside one fence. The patch is cut so the comment
    // stays within CommentText.MaxBytes, and cut again to half the room when a long backtick run makes the fence longer.
    public static string For(IReadOnlyList<FileChange> held)
    {
        var patch = string.Join('\n', held.Select(change => change.Patch.TrimEnd('\n')));
        var room = CommentText.MaxBytes - Encoding.UTF8.GetByteCount(Build(""));
        for (; room >= MinimumRoom; room /= 2)
        {
            var text = Build(CommentText.Cut(patch, room));
            if (Encoding.UTF8.GetByteCount(text) <= CommentText.MaxBytes)
            {
                return text;
            }
        }

        return Build("");
    }

    // Posted in place of the patch when the comment with the patch would be refused. The reason never holds the patch.
    public static string Withheld(string reason) => $"{Opening}\n\nThe patch could not be shown, {reason}.\n\n{Closing}";

    private static string Build(string patch) =>
        $"{Opening}\n\n<details>\n<summary>{Summary}</summary>\n\n{CommentText.Fenced(patch, "diff")}\n\n</details>\n\n{Closing}";
}

using System.Text;

namespace Cade.Application.Intake.PostedComments;

internal static class CommentBudget
{
    private const int MinimumRoom = 64;

    /// <summary>
    /// build must cut its variable part to the room it gets, in bytes, and leave it empty at room 0.
    /// The room is halved until the comment fits, because a fence grows with the longest backtick run in its part.
    /// </summary>
    public static string Fit(Func<int, string> build)
    {
        var empty = build(0);
        for (var room = CommentText.MaxBytes - Encoding.UTF8.GetByteCount(empty); room >= MinimumRoom; room /= 2)
        {
            var text = build(room);
            if (Fits(text))
            {
                return text;
            }
        }

        return empty;
    }

    private static bool Fits(string text) => Encoding.UTF8.GetByteCount(text) <= CommentText.MaxBytes;
}

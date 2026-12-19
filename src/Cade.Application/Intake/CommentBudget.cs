using System.Text;

namespace Cade.Application.Intake;

// PostCommentHandler refuses a body over CommentText.MaxBytes, so a comment around one untrusted part is cut to fit here.
internal static class CommentBudget
{
    private const int MinimumRoom = 64;

    // build(room) cuts its variable part to room bytes with CommentText.Cut, which leaves it empty at room 0. The fence
    // grows with the longest backtick run left in the part, so the part can fit its room and the comment still not fit.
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

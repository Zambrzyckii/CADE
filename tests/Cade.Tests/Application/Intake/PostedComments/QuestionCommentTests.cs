using System.Text;
using Cade.Application.Intake.PostedComments;

namespace Cade.Tests.Application.Intake.PostedComments;

public sealed class QuestionCommentTests
{
    [Fact]
    public void Question_is_fenced()
    {
        const string question = "Ask @owner about ![x](https://e.invalid/a)\n```\nnot a closing fence";

        var comment = QuestionComment.For(question);

        Assert.Contains(CommentText.Fenced(question), comment, StringComparison.Ordinal);
        Assert.StartsWith("The agent stopped to ask a question before it finished the task.", comment, StringComparison.Ordinal);
        Assert.Contains("````text\n" + question + "\n````", comment, StringComparison.Ordinal);
    }

    [Fact]
    public void Comment_explains_how_to_answer()
    {
        var comment = QuestionComment.For("Which branch?");

        Assert.EndsWith(
            "Reply in a comment on this issue. Your reply starts a new attempt with the question and your answer added to the task.",
            comment,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Question_comment_at_the_limit_fits()
    {
        var room = CommentText.MaxBytes - (Encoding.UTF8.GetByteCount(QuestionComment.For("q")) - 1);

        var fits = QuestionComment.For(new string('q', room));
        var over = QuestionComment.For(new string('q', room + 1));

        Assert.Equal(CommentText.MaxBytes, Encoding.UTF8.GetByteCount(fits));
        Assert.Contains(new string('q', room), fits, StringComparison.Ordinal);
        Assert.True(Encoding.UTF8.GetByteCount(over) <= CommentText.MaxBytes);
        Assert.Contains("[cut at ", over, StringComparison.Ordinal);
        Assert.EndsWith("your answer added to the task.", over, StringComparison.Ordinal);
    }
}

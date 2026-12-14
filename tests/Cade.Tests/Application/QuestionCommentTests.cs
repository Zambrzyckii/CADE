using Cade.Application.Intake;

namespace Cade.Tests.Application;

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
}

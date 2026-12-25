using System.Text;
using Cade.Application.Intake.PostedComments;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application.Intake.PostedComments;

public sealed class ReadinessCommentTests
{
    [Fact]
    public void Comment_lists_every_problem_inside_a_fence()
    {
        var comment = ReadinessComment.For(["the first problem", "the second problem"]);

        Assert.Contains(CommentText.Fenced("- the first problem\n- the second problem"), comment, StringComparison.Ordinal);
        Assert.Contains("agent:needs-spec", comment, StringComparison.Ordinal);
    }

    [Fact]
    public void Readiness_comment_at_the_limit_fits()
    {
        var room = CommentText.MaxBytes - (Encoding.UTF8.GetByteCount(ReadinessComment.For(["p"])) - 1);

        var fits = ReadinessComment.For([new string('p', room)]);
        var over = ReadinessComment.For([new string('p', room + 1)]);

        Assert.Equal(CommentText.MaxBytes, Encoding.UTF8.GetByteCount(fits));
        Assert.Contains(new string('p', room), fits, StringComparison.Ordinal);
        Assert.True(Encoding.UTF8.GetByteCount(over) <= CommentText.MaxBytes);
        Assert.Contains("[cut at ", over, StringComparison.Ordinal);
        Assert.EndsWith("once the task is ready.", over, StringComparison.Ordinal);
    }

    [Fact]
    public void Purpose_depends_only_on_the_problems()
    {
        string[] problems = ["the first problem", "the second problem"];

        var same = ReadinessComment.PurposeFor([.. problems]);
        var other = ReadinessComment.PurposeFor(["the first problem"]);
        var swapped = ReadinessComment.PurposeFor([problems[1], problems[0]]);

        Assert.Equal(ReadinessComment.PurposeFor(problems), same);
        Assert.NotEqual(same, other);
        Assert.NotEqual(same, swapped);
        Assert.All([same, other, swapped], purpose =>
        {
            Assert.True(TaskId.TryParse(purpose.Value, out _, out _), purpose.Value);
            Assert.Matches("^needs-spec-[0-9a-f]{12}$", purpose.Value);
        });
    }
}

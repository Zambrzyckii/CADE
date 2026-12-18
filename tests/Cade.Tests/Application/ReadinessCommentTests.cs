using Cade.Application.Intake;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application;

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

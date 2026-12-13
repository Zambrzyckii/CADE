using Cade.Domain.Errors;
using Cade.Domain.Reviews;

namespace Cade.Tests.Domain;

public sealed class ReviewVerdictTests
{
    [Fact]
    public void Request_for_changes_needs_a_reason()
    {
        Assert.Throws<InvalidInputException>(() =>
            ReviewVerdict.Create(ReviewDecision.RequestChanges, [], MergeRecommendation.NeedsOwner, []));
    }

    [Fact]
    public void Approval_may_have_no_reason()
    {
        var verdict = ReviewVerdict.Create(ReviewDecision.Approve, [], MergeRecommendation.MergeAsIs, []);

        Assert.Empty(verdict.Reasons);
        Assert.Empty(verdict.Findings);
    }

    [Fact]
    public void Text_over_the_limit_is_refused()
    {
        var tooLong = new string('a', ReviewVerdict.MaxTextLength + 1);

        Assert.Throws<InvalidInputException>(() =>
            ReviewVerdict.Create(ReviewDecision.Approve, [tooLong], MergeRecommendation.MergeAsIs, []));
        Assert.Throws<InvalidInputException>(() =>
            ReviewVerdict.Create(ReviewDecision.Approve, [], MergeRecommendation.MergeAsIs, [new ReviewFinding(tooLong, null)]));
        Assert.Throws<InvalidInputException>(() =>
            ReviewVerdict.Create(ReviewDecision.Approve, [""], MergeRecommendation.MergeAsIs, []));
        Assert.Throws<InvalidInputException>(() =>
            ReviewVerdict.Create(ReviewDecision.Approve, [], MergeRecommendation.MergeAsIs, [new ReviewFinding("x", "")]));
    }

    [Fact]
    public void More_than_fifty_findings_are_refused()
    {
        var findings = Enumerable.Range(0, ReviewVerdict.MaxItems + 1).Select(i => new ReviewFinding($"f{i}", null)).ToList();

        Assert.Throws<InvalidInputException>(() =>
            ReviewVerdict.Create(ReviewDecision.Approve, [], MergeRecommendation.MergeAsIs, findings));
    }
}

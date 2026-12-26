using Cade.Domain.Reviews;

namespace Cade.Tests.Domain.Reviews;

public sealed class ReviewVerdictTests
{
    [Fact]
    public void Request_for_changes_needs_a_reason()
    {
        Assert.Equal(
            "A request for changes needs at least one reason.",
            Refused(ReviewApproval.RequestChanges, [], MergeRecommendation.NeedsOwner, []));
    }

    [Fact]
    public void Approval_may_have_no_reason()
    {
        var verdict = ReviewVerdict.Create(ReviewApproval.Approve, [], MergeRecommendation.MergeAsIs, []);

        Assert.Empty(verdict.Reasons);
        Assert.Empty(verdict.Findings);
    }

    [Fact]
    public void Text_over_the_limit_is_refused()
    {
        var tooLong = new string('a', ReviewVerdict.MaxTextLength + 1);

        Assert.Equal(
            "A reason must have 1 to 2000 characters.",
            Refused(ReviewApproval.Approve, [tooLong], MergeRecommendation.MergeAsIs, []));
        Assert.Equal(
            "A finding text must have 1 to 2000 characters.",
            Refused(ReviewApproval.Approve, [], MergeRecommendation.MergeAsIs, [new ReviewFinding(tooLong, null)]));
        Assert.Equal(
            "A reason must have 1 to 2000 characters.",
            Refused(ReviewApproval.Approve, [""], MergeRecommendation.MergeAsIs, []));
        Assert.Equal(
            "A finding path must not be empty.",
            Refused(ReviewApproval.Approve, [], MergeRecommendation.MergeAsIs, [new ReviewFinding("x", "")]));
    }

    [Fact]
    public void More_than_fifty_findings_are_refused()
    {
        var findings = Enumerable.Range(0, ReviewVerdict.MaxItems + 1).Select(i => new ReviewFinding($"f{i}", null)).ToList();

        Assert.Equal(
            "A verdict holds at most 50 reasons and 50 findings.",
            Refused(ReviewApproval.Approve, [], MergeRecommendation.MergeAsIs, findings));
    }

    [Fact]
    public void More_than_fifty_reasons_are_refused()
    {
        var reasons = Enumerable.Repeat("r", ReviewVerdict.MaxItems + 1).ToList();

        Assert.Equal(
            "A verdict holds at most 50 reasons and 50 findings.",
            Refused(ReviewApproval.RequestChanges, reasons, MergeRecommendation.NeedsOwner, []));
    }

    [Fact]
    public void Limits_themselves_are_accepted()
    {
        var text = new string('a', ReviewVerdict.MaxTextLength);
        var reasons = Enumerable.Repeat(text, ReviewVerdict.MaxItems).ToList();
        var findings = Enumerable.Repeat(new ReviewFinding(text, "src/A.cs"), ReviewVerdict.MaxItems).ToList();

        var verdict = ReviewVerdict.Create(ReviewApproval.RequestChanges, reasons, MergeRecommendation.NeedsOwner, findings);

        Assert.Equal(ReviewVerdict.MaxItems, verdict.Reasons.Count);
        Assert.Equal(ReviewVerdict.MaxItems, verdict.Findings.Count);
    }

    private static string Refused(
        ReviewApproval approval,
        IReadOnlyList<string> reasons,
        MergeRecommendation recommendation,
        IReadOnlyList<ReviewFinding> findings)
    {
        Assert.False(ReviewVerdict.TryCreate(
            approval: approval, reasons: reasons, recommendation: recommendation, findings: findings, verdict: out var verdict,
            problem: out var problem));
        Assert.Null(verdict);
        return problem;
    }
}

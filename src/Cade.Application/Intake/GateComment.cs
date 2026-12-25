using Cade.Application.Policy;
using Cade.Domain.Reviews;

namespace Cade.Application.Intake;

public static class GateComment
{
    private const string Closing =
        "CADE does not merge at level Ask. Merge or close the pull request, or reply /fix and the change you want.";

    /// <summary>The fired rules hold paths and patterns, so they stand only inside the fence and only they are cut.</summary>
    public static string For(GateResult gate, MergeProposal? proposal)
    {
        var rules = string.Join('\n', gate.Fired.Select(rule => $"{rule.Category}, {rule.Detail}"));
        return CommentBudget.Fit(room => Build(gate, proposal, CommentText.Cut(rules, room)));
    }

    private static string Build(GateResult gate, MergeProposal? proposal, string rules)
    {
        var parts = new List<string> { $"CADE put this pull request in the category {gate.Category}." };
        parts.Add(gate.IsRoutine
            ? "No rule of the policy gate fired."
            : "These rules need the owner's decision.\n\n" + CommentText.Fenced(rules));
        if (proposal is not null)
        {
            parts.Add(proposal.Recommendation == MergeRecommendation.MergeAsIs
                ? "The reviewer proposes to merge it as is."
                : "The reviewer proposes that the owner reviews it before merging.");
        }

        parts.Add(Closing);
        return string.Join("\n\n", parts);
    }
}

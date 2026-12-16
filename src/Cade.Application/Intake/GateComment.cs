using System.Text;
using Cade.Application.Policy;
using Cade.Domain.Reviews;

namespace Cade.Application.Intake;

public static class GateComment
{
    private const int MinimumRoom = 64;

    private const string Closing =
        "CADE does not merge at level Ask. Merge or close the pull request, or reply /fix and the change you want.";

    // At most CommentText.MaxBytes. The fired rules hold paths and patterns, so they stand only inside the fence. When the
    // fence does not fit, the rules are cut to half the room again, and the opening and the closing line are never cut.
    public static string For(GateResult gate, MergeProposal? proposal)
    {
        var rules = string.Join('\n', gate.Fired.Select(rule => $"{rule.Category}, {rule.Detail}"));
        var room = CommentText.MaxBytes - Encoding.UTF8.GetByteCount(Build(gate, proposal, ""));
        for (; room >= MinimumRoom; room /= 2)
        {
            var text = Build(gate, proposal, CommentText.Cut(rules, room));
            if (Encoding.UTF8.GetByteCount(text) <= CommentText.MaxBytes)
            {
                return text;
            }
        }

        return Build(gate, proposal, "");
    }

    private static string Build(GateResult gate, MergeProposal? proposal, string rules)
    {
        var parts = new List<string> { $"CADE put this pull request in the category {gate.Category}." };
        parts.Add(gate.IsRoutine ? "No rule of the policy gate fired." : "These rules need the owner's decision.\n\n" + CommentText.Fenced(rules));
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

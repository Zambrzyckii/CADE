using System.Globalization;
using Cade.Domain.Planning;
using Cade.Domain.Tasks;

namespace Cade.Adapters.ClaudeCode.Answers.Split;

internal sealed record SplitDto(ChildDto[] Children)
{
    /// <summary>Null for a null child, because RespectNullableAnnotations does not reach the items of an array.</summary>
    public SplitAnswer? ToAnswer()
    {
        if (Children.Any(child => child is null))
        {
            return null;
        }

        var titleProblems = Children
            .Select((child, index) => TaskTitle.TryParse(child.Title, out _, out var rule)
                ? null
                : string.Create(CultureInfo.InvariantCulture, $"child {index + 1}: {rule}"))
            .OfType<string>()
            .ToList();
        if (titleProblems.Count > 0)
        {
            return new SplitAnswer.Refused(titleProblems);
        }

        return SplitProposal.TryCreate([.. Children.Select(child => child.ToChild())], out var proposal, out var problems)
            ? new SplitAnswer.Accepted(proposal)
            : new SplitAnswer.Refused(problems);
    }
}

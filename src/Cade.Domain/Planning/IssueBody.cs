using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Domain.Planning;

public sealed record IssueBody(
    TaskTitle Title, string Goal, string AcceptanceCriteria, TaskKind Kind, string? Area, string? OutOfScope)
{
    private const string BlockSeparator = "\n\n";
    private const string HeadingMarker = "### ";

    /// <summary>
    /// Renders the markdown as the issue form does, so <see cref="TaskSpec"/> reads it like an issue the owner filled in.
    /// The marker stands before the first heading, where <see cref="TaskSpec"/> reads no section.
    /// The title is not part of the result, because the issue carries it.
    /// </summary>
    public string Render(string? marker, IssueNumber? parent, IReadOnlyList<IssueNumber> dependsOn)
    {
        var blocks = new List<string>();
        if (marker is not null)
        {
            blocks.Add(marker);
        }

        AddSection(blocks, "Goal", Goal);
        AddSection(blocks, "Acceptance criteria", AcceptanceCriteria);
        AddSection(blocks, "Kind", TaskKindNames.Name(Kind));
        AddSection(blocks, "Area", Area);
        AddSection(blocks, "Out of scope", OutOfScope);
        AddSection(blocks, "Parent", parent is { } number ? $"#{number}" : null);
        AddSection(blocks, "Depends on", string.Join('\n', dependsOn.Select(dependency => $"- #{dependency}")));
        return string.Join(BlockSeparator, blocks) + "\n";
    }

    private static void AddSection(List<string> blocks, string heading, string? text)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            blocks.Add(HeadingMarker + heading + BlockSeparator + text.Trim());
        }
    }
}

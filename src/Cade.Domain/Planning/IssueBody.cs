using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Domain.Planning;

// The fields of the issue form without Parent and Depends on. Every issue CADE creates is rendered from one.
public sealed record IssueBody(
    TaskTitle Title, string Goal, string AcceptanceCriteria, TaskKind Kind, string? Area, string? OutOfScope)
{
    private const string BlockSeparator = "\n\n";
    private const string HeadingMarker = "### ";

    // The markdown of the issue in the rendering of the issue form, so TaskSpec reads it as it reads an issue the owner
    // filled in. The marker comes first, before the first heading, where TaskSpec reads no section. The title is not part
    // of it, the issue carries it.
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

using Cade.Application.Intake.Labels;
using Cade.Application.Panel;
using Cade.Application.Panel.Items;
using Cade.Domain.Repositories.Items;
using Cade.Panel.Api.Commands;
using Cade.Panel.Api.ItemActions;

namespace Cade.Panel.Api.Repositories;

internal sealed record ItemResponseDto(
    ItemLineDto Line, string Repository, string Url, string Text, string Author, string OpenedBy,
    PullRequestFactsDto? PullRequest, IReadOnlyList<string> RepositoryLabels, ItemOfferDto Offer, CommandOfferDto? Commands)
{
    private const string OpenedByCade = "cade";
    private const string OpenedByOwner = "you";
    private const string OpenedByAnother = "other";

    private static readonly HashSet<string> LabelsOfCade =
        new([AgentLabels.Start, .. AgentLabels.Writable], StringComparer.OrdinalIgnoreCase);

    public static ItemResponseDto For(CopiedItemDetail detail, TaskRow? task, ItemOfferDto offer, CommandOfferDto? commands)
    {
        var item = detail.Item;
        var pullRequest = item.PullRequest is { } facts ? PullRequestFactsDto.For(facts, item.Checks) : null;

        return new ItemResponseDto(
            Line: ItemLineDto.For(item, task),
            Repository: item.Id.Repository.Value,
            Url: GitHubLinks.ItemOf(item.Id.Repository, item.Kind, item.Id.Number),
            Text: detail.Body,
            Author: item.Author.Login,
            OpenedBy: OpenerOf(item),
            PullRequest: pullRequest,
            RepositoryLabels: [.. detail.RepositoryLabels.Where(label => !LabelsOfCade.Contains(label))],
            Offer: offer,
            Commands: commands);
    }

    private static string OpenerOf(CopiedItem item)
    {
        var isOfCade = item.Kind == RepositoryItemKind.PullRequest ? item.Task is not null : item.IsFinding;
        if (isOfCade)
        {
            return OpenedByCade;
        }

        return item.ByOwner ? OpenedByOwner : OpenedByAnother;
    }
}

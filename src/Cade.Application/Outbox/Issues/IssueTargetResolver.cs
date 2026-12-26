using Cade.Application.Ports.Repositories;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox.Issues;

public sealed class IssueTargetResolver(IRepositoryHost host)
{
    public async Task<IssueNumber> NumberOfAsync(
        RepositoryId repository, IssueTarget target, SecretSet secrets, CancellationToken ct)
    {
        if (target.IssueNumber is { } number)
        {
            return new IssueNumber(number);
        }

        var head = target.PullRequestHead
            ?? throw new InvalidOperationException("The target names neither an issue nor a pull request.");
        var pullRequest = await host.FindOpenPullRequestAsync(repository, head, baseBranch: null, secrets, ct)
            ?? throw new StateChangedException($"No open pull request has the head {head.Value}.");
        return IssueNumber.Of(new PullRequestNumber(pullRequest.Ref.Number));
    }
}

using Cade.Application.Ports;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox;

public sealed class IssueTargetResolver(IRepositoryHost host)
{
    public async Task<int> NumberOfAsync(RepositoryId repository, IssueTarget target, SecretSet secrets, CancellationToken ct)
    {
        if (target.IssueNumber is { } number)
        {
            return number;
        }

        var head = target.PullRequestHead
            ?? throw new InvalidOperationException("The target names neither an issue nor a pull request.");
        return await host.FindOpenPullRequestNumberAsync(repository, head, secrets, ct)
            ?? throw new StateChangedException($"No open pull request has the head {head.Value}.");
    }
}

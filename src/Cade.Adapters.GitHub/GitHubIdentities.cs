using System.Collections.Concurrent;
using Cade.Domain.Issues;
using Cade.Domain.Secrets;

namespace Cade.Adapters.GitHub;

internal sealed class GitHubIdentities(GitHubClients clients)
{
    private readonly ConcurrentDictionary<string, HostUser> _identities = new();

    public async Task<HostUser> IdentityAsync(SecretSet secrets, CancellationToken ct)
    {
        var token = secrets.Get(GitHubSecretKeys.Token).Value;
        if (_identities.TryGetValue(token, out var identity))
        {
            return identity;
        }

        var user = await GitHubCalls.Guard(() => clients.For(secrets).User.Current().WaitAsync(ct), "the user of the token", ct);
        identity = new HostUser(user.Id, user.Login);
        _identities[token] = identity;
        return identity;
    }
}

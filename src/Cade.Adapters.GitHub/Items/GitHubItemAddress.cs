using System.Globalization;
using Cade.Domain.Repositories.Items;
using Octokit;

namespace Cade.Adapters.GitHub.Items;

internal static class GitHubItemAddress
{
    // GitHub redirects the read of a transferred issue, so the answer can be an issue of another repository.
    public static async Task<bool> IsAskedAsync(
        IRepositoriesClient repositories, RepositoryItemId item, string? url, CancellationToken ct)
    {
        var (repository, number) = item;
        if (NamedBy(url) is not { } named)
        {
            return false;
        }

        if (named.Number != number.Value)
        {
            return false;
        }

        if (IsSameName(named.FullName, repository.Value))
        {
            return true;
        }

        var asked = await repositories.Get(repository.Owner, repository.Name).WaitAsync(ct);
        return IsSameName(named.FullName, asked.FullName);
    }

    private static (string FullName, int Number)? NamedBy(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address))
        {
            return null;
        }

        if (address.AbsolutePath.Split('/') is not [.., "repos", var owner, var name, "issues", var last])
        {
            return null;
        }

        var isNumber = int.TryParse(last, NumberStyles.None, CultureInfo.InvariantCulture, out var number);
        return isNumber ? ($"{owner}/{name}", number) : null;
    }

    private static bool IsSameName(string named, string? other) =>
        string.Equals(named, other, StringComparison.OrdinalIgnoreCase);
}

using Cade.Adapters.Local.WorkspaceGit;
using Cade.Domain.Errors;
using LibGit2Sharp;

namespace Cade.Tests.Adapters.Local.WorkspaceGit;

public sealed class GitCallTests
{
    [Fact]
    public async Task Aborted_transfer_becomes_the_cancellation_of_the_token()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var error = Assert.ThrowsAny<OperationCanceledException>(
            () => GitCall.Run<int>(() => throw new UserCancelledException("aborted"), cancellation.Token));

        Assert.Equal(cancellation.Token, error.CancellationToken);
    }

    [Fact]
    public void Abort_without_a_cancelled_token_passes_unchanged()
    {
        var failure = new UserCancelledException("aborted");

        var error = Assert.Throws<UserCancelledException>(() => GitCall.Run<int>(() => throw failure, CancellationToken.None));

        Assert.Same(failure, error);
    }

    [Fact]
    public void Missing_branch_or_commit_is_a_state_change()
    {
        var failure = new NotFoundException("reference 'refs/heads/main' not found");

        var error = Assert.Throws<StateChangedException>(() => GitCall.Run<int>(() => throw failure));

        Assert.Equal("Git cannot find a branch, commit or object: reference 'refs/heads/main' not found", error.Message);
        Assert.Same(failure, error.InnerException);
    }

    [Fact]
    public void Action_is_translated_the_same_way()
    {
        Assert.Throws<StateChangedException>(
            () => GitCall.Run(() => throw new NotFoundException("object not found"), CancellationToken.None));
    }

    [Fact]
    public void Other_git_failure_passes_unchanged()
    {
        var failure = new LibGit2SharpException("unexpected http status code: 502");

        var error = Assert.Throws<LibGit2SharpException>(() => GitCall.Run<int>(() => throw failure));

        Assert.Same(failure, error);
    }
}

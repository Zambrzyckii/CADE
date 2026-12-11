namespace Apss.Worker.Delivery;

public interface IPullRequestOpener
{
    Task<Uri> OpenOrReuseAsync(PullRequestDraft draft, CancellationToken ct);
}

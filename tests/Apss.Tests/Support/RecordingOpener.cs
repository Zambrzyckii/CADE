using Apss.Worker.Delivery;

namespace Apss.Tests.Support;

public sealed class RecordingOpener : IPullRequestOpener
{
    private readonly List<PullRequestDraft> _drafts = [];

    public IReadOnlyList<PullRequestDraft> Drafts => _drafts;

    public Task<Uri> OpenOrReuseAsync(PullRequestDraft draft, CancellationToken ct)
    {
        _drafts.Add(draft);
        return Task.FromResult(new Uri("https://example.invalid/pr/1"));
    }
}

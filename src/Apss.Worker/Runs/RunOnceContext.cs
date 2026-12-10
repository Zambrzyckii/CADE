using Apss.Worker.Config;
using Apss.Worker.Delivery;
using Apss.Worker.Sandbox;
using LibGit2Sharp;

namespace Apss.Worker.Runs;

public sealed record RunOnceContext(
    ApssOptions Options,
    ApssPaths Paths,
    ISandboxRuntime Runtime,
    Func<string, IPullRequestOpener> OpenerFor,
    Func<DateTimeOffset, Signature> AuthorFor,
    Func<string, CancellationToken, Task<string>> ImageIdOf,
    TimeProvider Clock);

using Cade.Worker.Config;
using Cade.Worker.Delivery;
using Cade.Worker.Sandbox;
using LibGit2Sharp;

namespace Cade.Worker.Runs;

public sealed record RunOnceContext(
    CadeOptions Options,
    CadePaths Paths,
    ISandboxRuntime Runtime,
    Func<string, IPullRequestOpener> OpenerFor,
    Func<DateTimeOffset, Signature> AuthorFor,
    Func<string, CancellationToken, Task<string>> ImageIdOf,
    TimeProvider Clock);

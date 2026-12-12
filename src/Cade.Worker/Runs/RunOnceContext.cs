using Cade.Adapters.Local.Storage;
using Cade.Application.Ports;
using Cade.Application.Sandbox;
using Cade.Worker.Config;
using Cade.Worker.Delivery;
using LibGit2Sharp;

namespace Cade.Worker.Runs;

internal sealed record RunOnceContext(
    CadeOptions Options,
    StorageLayout Layout,
    HarnessLocation Harness,
    IWorkspaceStore WorkspaceStore,
    ISecretStore SecretStore,
    ISandboxRuntime Runtime,
    Func<string, IPullRequestOpener> OpenerFor,
    Func<DateTimeOffset, Signature> AuthorFor,
    TimeProvider Clock);

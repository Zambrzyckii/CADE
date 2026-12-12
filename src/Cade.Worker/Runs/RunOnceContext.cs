using Cade.Adapters.Local.Storage;
using Cade.Application.Ports;
using Cade.Application.Sandbox;
using Cade.Worker.Config;
using Cade.Worker.Delivery;

namespace Cade.Worker.Runs;

internal sealed record RunOnceContext(
    CadeOptions Options,
    StorageLayout Layout,
    IHarness Harness,
    IWorkspaceStore WorkspaceStore,
    IWorkspaceGit Git,
    ISecretStore SecretStore,
    ISandboxRuntime Runtime,
    Func<string, IPullRequestOpener> OpenerFor,
    ICommitAuthorSource Authors,
    TimeProvider Clock);

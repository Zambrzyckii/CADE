using Cade.Adapters.Local.Storage;
using Cade.Application.Ports;
using Cade.Application.Sandbox;
using Cade.Worker.Config;

namespace Cade.Worker.Runs;

internal sealed record RunOnceContext(
    CadeOptions Options,
    StorageLayout Layout,
    IHarness Harness,
    IWorkspaceStore WorkspaceStore,
    IWorkspaceGit Git,
    ISecretStore SecretStore,
    ISandboxRuntime Runtime,
    IRepositoryHost RepositoryHost,
    ICommitAuthorSource Authors,
    IRunRecordStore Records,
    TimeProvider Clock);

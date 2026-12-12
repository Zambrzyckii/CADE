# Solution

## Purpose

CADE is built from seven projects under `src/` and one test project. `Cade.Domain` holds the language of CADE and
references nothing. `Cade.Application` holds the core and references the domain. Four adapter projects each wrap one
technology, and `Cade.Worker` is the host that references the core and the adapters. The split keeps each technology
in one place and lets a test check the dependency rules instead of review alone.

`Cade.Domain` holds the value objects for task, repository, branch, commit and run identity, the commit author, the pull
request draft, the workspace, its location and its retained state, the task spec parser, the secret types, the agent
events with the agent telemetry and the agent version, the harness version, the domain exceptions, and the run outcome
with its rules. The run record is also there, with its four parts `RunIdentity`, `RunProvenance`, `AgentTelemetry` and
`RunResult`, and so is the `Run` entity that collects the facts of one run. `Cade.Application` holds the ports
`IAgentCli`, `IRunOutput`, `IRunOutputStore`, `IRunRecordStore`, `ISandboxRuntime`, `ISecretStore`, `IWorkspaceStore`,
`IWorkspaceGit`, `IHarness`, `ICommitAuthorSource` and `IRepositoryHost`. It also holds the agent runner, the sandbox
session and spec, the delivery types with the secret scan policy and the pull request body, and the prompt template. It
also holds the run flow, which is `RunService`, `RunPreparation`, `RunPipeline`, `RunFinalizer` and `ProvenanceFactory`,
the types they pass around (`RunRequest`, `PreparedRun`, `RunContext`, `RunReport` and `StepResult`) and the six steps
that implement `IRunStep`. The step order is written in one place, the list in `AddCadeApplication`, and a new step is
one class and one line there. `AddCadeApplication` also registers `TimeProvider.System` when nothing else is registered,
and `AddRequiredSecret` registers the secret keys that the secrets file must hold. The adapters hold one technology
each.

| Project | Implements |
|---|---|
| `Cade.Adapters.ClaudeCode` | `ClaudeCodeCli` and the stream parser behind `IAgentCli`, and the secret key of the Claude token |
| `Cade.Adapters.Docker` | `DockerSandboxRuntime` behind `ISandboxRuntime`, with its container factory, output reader, proxy environment and `DockerSandboxOptions` |
| `Cade.Adapters.Local` | `SecretsFileStore` behind `ISecretStore`, `FileRunOutputStore` behind `IRunOutputStore`, `FileRunRecordStore` behind `IRunRecordStore`, `GitWorkspaceStore` behind `IWorkspaceStore`, `GitWorkspaceGit` behind `IWorkspaceGit`, `GitHarness` behind `IHarness` and `GitConfigCommitAuthor` behind `ICommitAuthorSource` |
| `Cade.Adapters.GitHub` | `GitHubRepositoryHost` behind `IRepositoryHost`, its `GitHubOptions`, and the secret key of the GitHub token |

`Cade.Worker` holds `Program.cs`, which reads the task, builds the adapters and the services and prints the result,
`CadeOptions` and `TaskFile`.

## How it works

```mermaid
flowchart LR
    W[Cade.Worker] --> A[Cade.Application]
    W --> CC[Cade.Adapters.ClaudeCode]
    W --> DK[Cade.Adapters.Docker]
    W --> LO[Cade.Adapters.Local]
    W --> GH[Cade.Adapters.GitHub]
    CC --> A
    DK --> A
    LO --> A
    GH --> A
    A --> D[Cade.Domain]
    T[Cade.Tests] --> W
```

| Project | May reference | Packages it declares |
|---|---|---|
| `Cade.Domain` | nothing | none |
| `Cade.Application` | `Cade.Domain` | `Microsoft.Extensions.Logging.Abstractions`, `Microsoft.Extensions.Options.ConfigurationExtensions` |
| `Cade.Adapters.ClaudeCode` | `Cade.Application` | none |
| `Cade.Adapters.Docker` | `Cade.Application` | `Docker.DotNet.Enhanced` |
| `Cade.Adapters.Local` | `Cade.Application` | `LibGit2Sharp` |
| `Cade.Adapters.GitHub` | `Cade.Application` | `Octokit` |
| `Cade.Worker` | `Cade.Application` and the four adapters | `Microsoft.Extensions.Hosting` |

These rules follow from the table.

- The domain depends on nothing.
- The application layer depends on the domain and on the two abstraction packages only.
- Each adapter depends on `Cade.Application` and on its one technology. Adapters never reference each other.
- Only `Cade.Worker` references adapters.
- Docker.DotNet, LibGit2Sharp and Octokit each live in exactly one project.

### Package versions

`Directory.Packages.props` turns on central package management, turns off `VersionOverride` and holds the version of
every package. A `PackageReference` in a project file names the package and sets no `Version` or `VersionOverride`.
The shared build files `Directory.Build.props`, `Directory.Build.targets` and `Directory.Packages.props` declare no
`PackageReference`, `GlobalPackageReference` or `ProjectReference`, because such an item would reach every project.

### InternalsVisibleTo

`Directory.Build.props` gives every project except `Cade.Tests` two `InternalsVisibleTo` entries, one for `Cade.Tests`
and one for `Cade.Worker`. The first lets the tests reach `internal` types. The second is temporary. `Program.cs` uses
Docker.DotNet directly and constructs the internal adapter classes by hand, and the entry goes away when that code
lives in the adapters.

## Tests

`tests/Cade.Tests/Architecture` checks the rules above on every test run, and it is part of the fast set that needs no
Docker. `ProjectRules.All` is the single table. It has one `ProjectRule` per project under `src/`, in the order of
the table above, and each rule lists three things.

| Field | Meaning |
|---|---|
| `Projects` | The project references the project file may declare |
| `Packages` | The package references the project file may declare |
| `Assemblies` | The assemblies the compiled project may reference besides the shared framework |

`ProjectRules.Allows` accepts an assembly that equals an allowed name or starts with it followed by a dot. That is how
`Docker.DotNet` covers `Docker.DotNet.Handler.Abstractions` and the Worker's `Microsoft.Extensions` covers every
hosting assembly. `ProjectRules.Abstractions` lists the seven assemblies that `Cade.Application` may reach through its
two packages.

| Test class | Test | What it checks |
|---|---|---|
| `DependencyRulesTests` | `Every_source_project_has_a_rule` | the project files under `src/` and the rows of `ProjectRules.All` are the same set, and the message names each extra or missing one |
| `DependencyRulesTests` | `Project_file_declares_only_allowed_references` | every `ProjectReference` and `PackageReference` of the project file is in its rule |
| `DependencyRulesTests` | `Compiled_assembly_references_only_allowed_assemblies` | every assembly the compiled project references is in the shared framework or in its rule |
| `DependencyRulesTests` | `Technology_package_is_declared_by_exactly_one_project` | `Docker.DotNet.Enhanced`, `LibGit2Sharp` and `Octokit` are declared by their one owning adapter and by no other project under `src/` |
| `SolutionStructureTests` | `No_project_sets_a_package_version` | `Directory.Packages.props` sets `ManagePackageVersionsCentrally` to `true` and `CentralPackageVersionOverrideEnabled` to `false`, and no project under `src/` or `tests/` sets a `Version` or `VersionOverride` on a `PackageReference` |
| `SolutionStructureTests` | `Shared_build_files_declare_no_references` | no `Directory.Build.props`, `Directory.Build.targets` or `Directory.Packages.props` in the repository, outside `bin`, `obj` and `internal`, declares a `PackageReference`, `GlobalPackageReference` or `ProjectReference` |
| `SolutionStructureTests` | `Solution_lists_every_ruled_project_and_the_tests` | `Cade.slnx` lists every project of `ProjectRules.All` and `tests/Cade.Tests/Cade.Tests.csproj` |

The project file level reads only the project files, and `Shared_build_files_declare_no_references` closes the other way a reference could reach a project. The two levels catch different mistakes. The project file shows what a project declares. The compiled assembly shows
what its code uses, including a package that reaches it transitively through a project reference. An assembly
belongs to the shared framework when its `.dll` is in the folder of the `Microsoft.NETCore.App` runtime that runs the
tests, so every package assembly stays visible to the check. The compiled check can only see code that exists, so a
project with no code references nothing.

A new project under `src/` needs its row in `ProjectRules.All` in the same commit, or `Every_source_project_has_a_rule`
fails. A new technology package needs an owning adapter row and one `InlineData` line of
`Technology_package_is_declared_by_exactly_one_project`. A row changes only when the design of the dependency rules
changes, never to make a build pass.

`ProjectRules.WorkerTransitional` is the one temporary allowance. It lets the compiled `Cade.Worker` reference
`Docker.DotNet`, `LibGit2Sharp` and `Octokit`. The Worker code uses Docker.DotNet in `Program.cs`, and none of it
uses LibGit2Sharp or Octokit any more. Like the
`Cade.Worker` entry of `InternalsVisibleTo`, it goes away when that code lives in the adapters.

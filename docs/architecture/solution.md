# Solution

## Purpose

CADE is built from eleven projects under `src/` and one test project. `Cade.Domain` holds the language of CADE and
references nothing. `Cade.Application` holds the core and references the domain. Seven adapter projects each wrap one
technology. `Cade.Worker` and `Cade.Panel` are the applications, each a process of its own that references the core and
the adapters it needs. The split keeps each technology in one place and lets a test check the dependency rules instead
of review alone.

`Cade.Domain` holds the value objects for task, repository, branch, commit and run identity, the finding and job keys,
the new finding of a run, the commit author, the pull request draft, the workspace, its location and the result of
archiving it, the task spec parser, the secret types, the agent events with the agent telemetry and the agent version,
the harness version, the domain exceptions, `EnumNames<T>` with the name tables beside their enums (`TaskStateNames`,
`TaskKindNames`, `TaskSourceNames`, `RunKindNames`, `RunOutcomeNames`, `AgentDocumentOutcomeNames`,
`PullRequestStateNames`, `RepositoryItemKindNames`, `RepositoryItemStateNames`, `CommitChecksStatusNames`,
`MergeDecisionNames`, `MergeRecommendationNames`, `ReviewApprovalNames`, `FindingSourceNames`,
`FindingVerdictNames`, `JobOutcomeNames` and `JobProgressNames`), and the run outcome with its rules. The run record is
also there, with its four parts `RunIdentity`, `RunProvenance`, `AgentTelemetry` and `RunResult`, and so is the `Run`
entity that collects the facts of one run. The folder `Runs/AgentDocuments/` holds `AgentDocumentOutcome`,
`AgentDocumentLimits`, `PictureName`, `PictureFormat` and `PictureFormats`. The folder `Repositories/Items/` holds what
describes an issue or a pull request of a repository, which is `RepositoryItemId`, `RepositoryItemSnapshot`,
`PullRequestDetail` and the enums `RepositoryItemKind`, `RepositoryItemState` and `CommitChecksStatus` with their name
tables. `Cade.Application` holds the ports
`IAgentCli`, `IRunEvents`, `IRunEventSource`, `IRunOutput`,
`IRunOutputStore`, `IRunRecordStore`, `IRunEvidenceStore`, `IRoleSettingsStore`, `IFindingStore`, `IJobLedger`,
`IPanelQueries`, `ISpanQueries`,
`IStatisticsQueries`, `ICommandQueries`, `ISandboxRuntime`, `ISecretStore`, `IWorkspaceStore`, `IWorkspaceGit`, `IPackageLockReader`,
`IHarness`, `ICommitAuthorSource`, `IRepositoryHost`, `IItemHost`, `IRepositoryCopyStore`, `IRepositoryCopyQueries`,
`ISchemaMigrator`,
`ITaskQueue`, `IDeliveryLedger`,
`IIssueLedger`,
`IRepositoryLock`, `IAutonomyPolicy`, `IHandoffStore`, `IAgentDocumentStore`, `IOutboxClaim`, `IOutboxStore` and
`ISpanStore`. `Cade.Application` keeps every
interface that an adapter project implements in its `Ports/` folder or a sub-folder of it, and it keeps an internal seam
such as `IOutboxHandler`, `IRunStep`, `ITaskStage` or `ILadderRung` in the folder of its feature. It also holds the
queue records in `Queue/` with `LeaseLostException` in `Queue/Leases/`, `OutboxActionTypeNames` in `Outbox/` and
`OwnerCommandKindNames` in `Intake/Commands/`, the agent runner, the sandbox session and spec, the delivery types with
the secret scan policy and the pull request body, and the prompt template. The folder `Outbox/Commands/`
holds `PostCommandHandler` with its `PostCommandPayload`, and `CommandMarker`, the marker of a command of the owner, see
[Outbox](outbox.md#idempotency-keys). The folder `Outbox/Items/` holds `ItemActionRunner`, `ItemActionLimits`,
`ItemRefusals` and `ItemWriteResult`, see [Outbox](outbox.md#actions-of-an-item). The folder `RepositoryCopy/` holds `WatchedRepository`, `RepositoryReading`,
`CopyState`, `ChecksDue`, `CopyIntervals`, `RepositoryCopyOptions`, `RepositoryCopier` and `CopyReport`, see
[Repository copy](repository-copy.md). The folder `Agents/` holds `AgentRole`, the five roles of an agent, with
`AgentRoleNames` and `AgentRoles`. The folder `Agents/RoleSettings/` holds `RoleValues`, the five values of a role, and
`RoleValueChecks`, their rule, with its `BrokenValue`, see [Configuration](../operations/configuration.md#validation).
It also holds `StoredRoleValues`, `NewRoleValues` and `SettingsWriteResult`, which `IRoleSettingsStore` speaks in, and
`NoRoleSettingsStore`, its default, and `ValuesInForce`, which says whether the file or a row holds, and
`RoleProfiles`, which reads the values of a role and records those of the file, see [Role settings](role-settings.md).
It also holds the run flow,
which is
`RunService`, `RunPreparation`, `RunPipeline`, `RunFinalizer` and `ProvenanceFactory`, the types they pass around
(`RunRequest` with its cases `ImplementRequest`, `FixRequest`, `ContinueRequest`, `ReviewRequest`, `PlanRequest`,
`SweepRequest` and `TriageRequest`, `PreparedRun`, `RunPreparationResult`, `RunServiceResult`, `RunContext`, `RunReport`
and `StepResult`), and the eight steps that implement `IRunStep`. The folder `Runs/Events/` holds what turns a run into
[run events](run-events.md). The folder `Panel/LiveView/` holds `RunEventLog` with its `RunSummary`, which keeps the run
events of the newest runs in memory, and `NoRunEventSource`, see [Run events](run-events.md#reading-the-stream). It also
holds `LiveRuns`, and the folder `Panel/` holds the rows of `IPanelQueries`, see [Panel](panel.md). The folder
`Panel/Timelines/` holds `SpanSearch`, with which `ISpanQueries` is asked, and `SpanKind`, `SpanKinds` and
`SpanAttributes`, the names a reader of spans needs, see [Telemetry](telemetry.md#reading-spans). The folder
`Panel/Statistics/` holds `StatisticsFacts` and the records of its facts, which `IStatisticsQueries` returns, see
[Database](database.md#what-the-statistics-page-reads). The folder `Panel/AgentDocuments/` holds `AgentDocumentCopy` and
`AgentPicture`, which `IAgentDocumentStore` returns, see
[Run records](run-records.md#the-document-of-an-agent). The folder
`Panel/Commands/` holds `SentCommand` and `TaskNote`, which `ICommandQueries` returns, see
[Panel](panel.md#what-is-read-of-commands). The folder
`Panel/Items/` holds `CopiedRepository`, `CopiedItem`, `CopiedItemDetail` and `SentItemAction`, which
`IRepositoryCopyQueries` returns, see
[Repository copy](repository-copy.md#the-read-port). The folder
`Runs/Kinds/` holds `RunKindDefinition`, `RunKindShape`, `SkillNeed` and one sub-folder for each kind, where its
definition stands beside its requests. The definitions are `ImplementKind` in `Implement/`, `FixKind` in `Fix/`, `ReviewKind` in
`Review/`, `PlanKind` in `Plan/`, `SweepKind` in `Sweep/` and `TriageKind` in `Triage/`. A definition says which
requests it serves, the `RunKind` its run records, the `Role` that follows from that kind and the `AgentProfile` that
`ProfileFrom` builds from the values of the role, its `RunKindShape`, its `PromptKind` and prompt values, and its steps. `FixKind` serves
both the `FixRequest` and the `ContinueRequest` and holds the step list of `ImplementKind`. The step order of a kind is
written in one place, its definition. The folder `Night/JobRuns/` holds `JobSpecs`, which writes the spec of a run that
a job owns, see [Agent run](agent-run.md#runs-of-a-job). `Night/Sweep/` holds `FindingsFile` and `FindingLine`, which
carry what a sweep wrote, and `SweepFindings`, which turns those lines into findings to store, see
[Agent run](agent-run.md#sweep-runs). `Night/Triage/` holds `TriageInput`, which holds what a triage reads within its limits,
and `TriageAnswers`, which redacts and checks what it returned, see [Agent run](agent-run.md#triage-runs), and
`FindingFiling` with `FindingIssues` and `TriagedFinding`, which turn an accepted answer into stored verdicts and
proposed issues, see [Intake](intake.md#the-filed-finding). `NightLoop` in `Night/` drives them with `NightWindow`,
`SelfStartCheck`, `SweepRuns` in `Sweep/`, `TriageRuns` in `Triage/` and `NightRuns` in `JobRuns/`, see
[Worker](worker.md#night-loop). `AddCadeApplication` registers its services by feature through the private `AddRunFlow`,
`AddVerification`, `AddOutboxHandlers`, `AddTaskStages` and `AddNight`. The folder `Telemetry/` holds `Spans` and
`RunMetrics`, through which the core starts its spans and records its metrics, `SpanRecord` with its `SpanMark`, which
is a finished span as `ISpanStore` takes it and `ISpanQueries` returns it, and `SpanStoreOptions` with its validator,
see [Telemetry](telemetry.md). A new step is one class, one `AddSingleton` line in `AddRunFlow`, and a constructor parameter and a list entry in the
definition that runs it. `AnswerStep` is the exception, because a kind builds it with its own outcome and error, so it
has no `AddSingleton` line. `AddRunFlow` registers each definition with one `AddRunKind<T>` line. The task pipeline is
in `Tasks/`. It holds `TaskPipeline`, `ITaskStage` with the running, verifying, reviewing and fixing stages and the
pass-through stage of the gate in `Tasks/Stages/`, `Attempt`, `FixPolicy`, `FixBriefs`, `LadderNotes` and
`DeliveryActions`, see [Task pipeline](task-pipeline.md). `AddCadeApplication` also registers `RoleProfiles`. It registers
`TimeProvider.System`, `NoRunEvents` and `NoRoleSettingsStore` when nothing else is registered, `AddCadePanel` registers `RunEventLog`, and `TimeProvider.System` and
`NoRunEventSource` when nothing else is registered, and `AddRequiredSecret` registers the secret keys that the secrets
file must hold. `SecretStores` holds the service key of the second `ISecretStore`, the one that reads the database
password file. `DecorationExtensions.Decorate` wraps a registered service in a decorator, and `AddMirrorLock` uses it to
wrap `IWorkspaceStore`, see [Task queue](task-queue.md#mirror-lock). The adapters hold one technology each.

| Project | Implements |
|---|---|
| `Cade.Adapters.ClaudeCode` | `ClaudeCodeCli` behind `IAgentCli`, the stream parser in the folder `StreamJson`, the schemas and readers of the structured answers in the folder `Answers`, and the secret key of the Claude token |
| `Cade.Adapters.Docker` | `DockerSandboxRuntime` behind `ISandboxRuntime`, with its container factory, output reader, proxy environment and `DockerSandboxOptions` |
| `Cade.Adapters.Local` | `SecretsFileStore` behind `ISecretStore`, `FileRunOutputStore` behind `IRunOutputStore`, `FileRunRecordStore` behind `IRunRecordStore`, `FileHandoffStore` behind `IHandoffStore`, `FileAgentDocumentStore` behind `IAgentDocumentStore` in the folder `Runs/AgentDocuments`, `GitWorkspaceStore` behind `IWorkspaceStore`, `LibGit2WorkspaceGit` behind `IWorkspaceGit`, `NpmPackageLockReader` behind `IPackageLockReader`, `GitHarness` behind `IHarness`, `HarnessAutonomyPolicy` behind `IAutonomyPolicy` and `GitConfigCommitAuthor` behind `ICommitAuthorSource`, and a second `SecretsFileStore` for the database password file, registered under the service key `SecretStores.Postgres` |
| `Cade.Adapters.GitHub` | `GitHubRepositoryHost` behind `IRepositoryHost` with its parts `GitHubPullRequests`, `GitHubIssues`, `GitHubIssueComments`, `GitHubIdentities` and `GitHubClients`, `GitHubItemHost` behind `IItemHost` in the folder `Items` with its parts `GitHubItemLists`, `GitHubItemAddress`, `GitHubItemSnapshots`, `GitHubCommitChecks` and `GitHubItemWrites`, its `GitHubOptions`, and the secret key of the GitHub token |
| `Cade.Adapters.Postgres` | `PostgresSchemaMigrator` behind `ISchemaMigrator` in the folder `Schema`, `PostgresTaskQueue` behind `ITaskQueue` in the folder `Queue`, `PostgresDeliveryLedger` behind `IDeliveryLedger` in the folder `Delivery`, `PostgresIssueLedger` behind `IIssueLedger` in the folder `Intake`, the three sharing the SQL helpers of `TaskSql` in `Queue`, `PostgresOutboxStore` and `PostgresOutboxClaim` behind `IOutboxStore` and `IOutboxClaim`, with the statements of an action of an item in `ItemOutboxSql` and the payload records of such actions in the folder `Outbox/Payloads/Items`, `PostgresRepositoryLock` behind `IRepositoryLock` in the folder `Workspaces`, `PostgresRepositoryCopyStore` behind `IRepositoryCopyStore` in the folder `RepositoryCopy`, `PostgresRoleSettingsStore` behind `IRoleSettingsStore` in the folder `RoleSettings`, which replaces `NoRoleSettingsStore`, `PostgresRunEvidenceStore` behind `IRunEvidenceStore`, `PostgresFindingStore` behind `IFindingStore` in the folder `Findings`, `PostgresJobLedger` behind `IJobLedger` in the folder `Night`, `PostgresPanelQueries` behind `IPanelQueries` in the folder `Panel`, `PostgresSpanStore` behind `ISpanStore` in the folder `Telemetry`, `PostgresSpanQueries` behind `ISpanQueries` in the folder `Panel/Timelines`, `PostgresStatisticsQueries` behind `IStatisticsQueries` in the folder `Panel/Statistics`, `PostgresCommandQueries` behind `ICommandQueries` in the folder `Panel/Commands`, `PostgresRepositoryCopyQueries` behind `IRepositoryCopyQueries` in the folder `Panel/Items`, `PostgresRunRecordStore`, which decorates `IRunRecordStore`, the data source factory, `PostgresOptions` and the secret key of the database password in the folder `Connection`, the migrations, `OutboxPayloadCodec` and `RunEvidenceCodec`, the two sharing the JSON options of `Json` in the folder `Jsonb` with `SpanJson`. The name tables it uses live beside their enums in `Cade.Domain` and `Cade.Application`, see [Database](database.md), [Task queue](task-queue.md), [Task states](task-states.md) and [Outbox](outbox.md) |
| `Cade.Adapters.OpenTelemetry` | The export of the spans and metrics of the core over OTLP, `SpanStoreExporter` in the folder `SpanExport`, which hands finished spans to `ISpanStore`, and its `TelemetryOptions`. It implements no port, see [Telemetry](telemetry.md) |
| `Cade.Adapters.Kafka` | `KafkaRunEvents` behind `IRunEvents`, which replaces `NoRunEvents` only when servers are named, `KafkaRunEventSource` behind `IRunEventSource`, which replaces `NoRunEventSource` on the same condition, its `KafkaOptions`, and the wire format in `RunEventCodec`, see [Run events](run-events.md) |

`Cade.Worker` is the composition root of the worker. `Program.cs` creates the host and calls the module extensions. The
order of those calls is meaningful, and `AddGitWorkspaces` and `AddPostgres` each throw `InvalidOperationException` when
`AddFileStorage` has not run before them. The folder `CommandLine` holds the argument grammar, the exit codes and the
command output. The folder `Commands` holds `TaskFile` and the three commands `worker`, `enqueue` and `retry`. The
folder `Hosting` holds the host lifecycle, and its sub-folder `Loops` holds the hosted services of the worker loops,
`StartupSignal` and `WorkerFailure`, see [Worker](worker.md). The Worker holds no adapter logic and reaches the
adapters only through their extension methods.

`Cade.Panel` is a second composition root, the one of the [panel](panel.md). `PanelHost.Build` creates its host and
`AddPanel` calls the module extensions of the core and of the Local, Postgres and Kafka adapters. The folder `Hosting`
holds the host, its options and `RunEventReaderService`, the folder `Security` holds the checks of a request, the
headers of an answer, the index page and what an exception may become, and the folder `Api` holds the route table of the
API, `GitHubLinks`, which belongs to no page, `Timelines`, which shapes the [timeline](panel.md#the-timeline) of an
attempt and of a night, `Commands`, which holds the two writes and the offer of commands, see
[Commands and the stop](panel.md#commands-and-the-stop), `Repositories`, which holds the
[routes of the repository copy](panel.md#the-routes-of-the-repositories), `ItemActions`, which holds what an item takes
and the write of its [actions](panel.md#actions-of-an-item), `Settings`, which holds the
[route of the settings](panel.md#the-route-of-the-settings) of the agent roles and their
[save](panel.md#the-save-of-the-settings) together with the [night run limit](panel.md#the-night-run-limit), and one
folder for each page with its handlers and the records of its answers. The hub is in `Api/Runs`. It is an ASP.NET Core
application and declares no package, because the framework comes with the runtime.

### Module extensions

Each project that registers services exposes one public static class in its root namespace. The two applications are the
exception, their classes are in their `Hosting` namespace.

| Project | Class | Extension methods |
|---|---|---|
| `Cade.Application` | `ApplicationServiceCollectionExtensions` | `AddCadeApplication`, `AddCadeQueue`, `AddCadeIntake`, `AddCadeRepositoryCopy`, `AddCadePanel`, `AddMirrorLock`, `AddRequiredSecret` |
| `Cade.Adapters.ClaudeCode` | `ClaudeCodeServiceCollectionExtensions` | `AddClaudeCodeAgent` |
| `Cade.Adapters.Docker` | `DockerServiceCollectionExtensions` | `AddDockerSandbox` |
| `Cade.Adapters.Local` | `LocalServiceCollectionExtensions` | `AddFileStorage`, `AddGitWorkspaces`, `AddGitHarness` |
| `Cade.Adapters.GitHub` | `GitHubServiceCollectionExtensions` | `AddGitHubDelivery` |
| `Cade.Adapters.Postgres` | `PostgresServiceCollectionExtensions` | `AddPostgres` |
| `Cade.Adapters.OpenTelemetry` | `OpenTelemetryServiceCollectionExtensions` | `AddOpenTelemetryExport` |
| `Cade.Adapters.Kafka` | `KafkaServiceCollectionExtensions` | `AddKafkaRunEvents`, `AddKafkaRunEventSource` |
| `Cade.Worker` | `WorkerServiceCollectionExtensions` | `AddWorkerLoops` |
| `Cade.Panel` | `PanelServiceCollectionExtensions` | `AddPanel` |

An extension that needs settings takes the `IConfiguration`, binds its section to an options class and validates it on
start. `AddGitWorkspaces` needs `AddFileStorage` first, because it uses the `StorageLayout` that `AddFileStorage`
registers, and it throws `InvalidOperationException` at composition time when that registration is missing. The
sections and the rules are in [Configuration](../operations/configuration.md).

## How it works

```mermaid
flowchart LR
    W[Cade.Worker] --> A[Cade.Application]
    W --> CC[Cade.Adapters.ClaudeCode]
    W --> DK[Cade.Adapters.Docker]
    W --> LO[Cade.Adapters.Local]
    W --> GH[Cade.Adapters.GitHub]
    W --> PG[Cade.Adapters.Postgres]
    W --> OT[Cade.Adapters.OpenTelemetry]
    W --> KA[Cade.Adapters.Kafka]
    P[Cade.Panel] --> A
    P --> LO
    P --> PG
    P --> KA
    CC --> A
    DK --> A
    LO --> A
    GH --> A
    PG --> A
    OT --> A
    KA --> A
    A --> D[Cade.Domain]
    T[Cade.Tests] --> W
    T --> P
```

| Project | May reference | Packages it declares |
|---|---|---|
| `Cade.Domain` | nothing | none |
| `Cade.Application` | `Cade.Domain` | `Microsoft.Extensions.Logging.Abstractions`, `Microsoft.Extensions.Options.ConfigurationExtensions` |
| `Cade.Adapters.ClaudeCode` | `Cade.Application` | none |
| `Cade.Adapters.Docker` | `Cade.Application` | `Docker.DotNet.Enhanced` |
| `Cade.Adapters.Local` | `Cade.Application` | `LibGit2Sharp` |
| `Cade.Adapters.GitHub` | `Cade.Application` | `Octokit` |
| `Cade.Adapters.Postgres` | `Cade.Application` | `Npgsql`, `Dapper` |
| `Cade.Adapters.OpenTelemetry` | `Cade.Application` | `OpenTelemetry.Extensions.Hosting`, `OpenTelemetry.Exporter.OpenTelemetryProtocol` |
| `Cade.Adapters.Kafka` | `Cade.Application` | `Confluent.Kafka` |
| `Cade.Worker` | `Cade.Application` and the seven adapters | `Microsoft.Extensions.Hosting` |
| `Cade.Panel` | `Cade.Application` and the Kafka, Postgres and Local adapters | none |

These rules follow from the table.

- The domain depends on nothing.
- The application layer depends on the domain and on the two abstraction packages only.
- Each adapter depends on `Cade.Application` and on its one technology. Adapters never reference each other.
- Only an application that runs as a process of its own references adapters, which are `Cade.Worker` and `Cade.Panel`.
- Docker.DotNet, LibGit2Sharp, Octokit, Npgsql, Dapper, OpenTelemetry and Confluent.Kafka each live in exactly one project.

### Package versions

`Directory.Packages.props` turns on central package management, turns off `VersionOverride` and holds the version of
every package. A `PackageReference` in a project file names the package and sets no `Version` or `VersionOverride`.
The shared build files `Directory.Build.props`, `Directory.Build.targets` and `Directory.Packages.props` declare no
`PackageReference`, `GlobalPackageReference` or `ProjectReference`, because such an item would reach every project.

### Analyzers

`Directory.Build.props` sets `TreatWarningsAsErrors` to `true` and `AnalysisLevel` to `latest-recommended`, so every
project builds with the recommended rule set of the SDK and a warning fails the build. It also sets
`GenerateDocumentationFile`, so the build reads every doc comment, and it turns off `CS1591`, which would ask for a doc
comment on every public member. Two rules are turned off in `.editorconfig`, each with `severity = none`.

| Rule | Scope | Reason |
|---|---|---|
| `CA1707` | the section `[tests/**.cs]`, so only files under `tests/` | Test method names keep their underscores, because the docs and the tests name a test by its method, for example `Mode_700_is_accepted`. `src` keeps the rule |
| `CA1716` | the section `[*.cs]`, so the whole code base | The rule guards names that clash with keywords of other .NET languages, mostly Visual Basic. CADE is written in C# and has no Visual Basic callers. Its fixes would rename the `when` parameter of `IWorkspaceGit` and the `Shared` test folder |

### InternalsVisibleTo

`Directory.Build.props` gives every project except `Cade.Tests` one `InternalsVisibleTo` entry, for `Cade.Tests`. It lets
the tests reach `internal` types. `Cade.Worker` and `Cade.Panel` have no entry, so they cannot construct an adapter
class and use the module extensions instead.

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
two packages. The row of `Cade.Panel` allows `Microsoft.AspNetCore`, `Microsoft.Extensions` and
`Microsoft.Net.Http.Headers`, because the check counts only the folder of `Microsoft.NETCore.App` as the framework.
`Microsoft.Net.Http.Headers` is an assembly of the ASP.NET Core shared framework whose name neither prefix covers, and
`Results.Bytes` has a parameter of one of its types.

| Test class | Test | What it checks |
|---|---|---|
| `DependencyRulesTests` | `Every_source_project_has_a_rule` | the project files under `src/` and the rows of `ProjectRules.All` are the same set, and the message names each extra or missing one |
| `DependencyRulesTests` | `Project_file_declares_only_allowed_references` | every `ProjectReference` and `PackageReference` of the project file is in its rule |
| `DependencyRulesTests` | `Compiled_assembly_references_only_allowed_assemblies` | every assembly the compiled project references is in the shared framework or in its rule |
| `DependencyRulesTests` | `Technology_package_is_declared_by_exactly_one_project` | `Docker.DotNet.Enhanced`, `LibGit2Sharp`, `Octokit`, `Npgsql`, `Dapper`, `OpenTelemetry.Extensions.Hosting`, `OpenTelemetry.Exporter.OpenTelemetryProtocol` and `Confluent.Kafka` are declared by their one owning adapter and by no other project under `src/` |
| `SolutionStructureTests` | `No_project_sets_a_package_version` | `Directory.Packages.props` sets `ManagePackageVersionsCentrally` to `true` and `CentralPackageVersionOverrideEnabled` to `false`, and no project under `src/` or `tests/` sets a `Version` or `VersionOverride` on a `PackageReference` |
| `SolutionStructureTests` | `Shared_build_files_declare_no_references` | no `Directory.Build.props`, `Directory.Build.targets` or `Directory.Packages.props` in the repository, outside `bin`, `obj`, `internal`, `node_modules`, `.angular` and `dist`, declares a `PackageReference`, `GlobalPackageReference` or `ProjectReference` |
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

The compiled `Cade.Worker` may not reference `Docker.DotNet`, `LibGit2Sharp`, `Octokit`, `Npgsql`, `Dapper`,
`OpenTelemetry` or `Confluent.Kafka`, so the Worker cannot reach past the adapters. The compiled `Cade.Panel` may
reference none of them either.

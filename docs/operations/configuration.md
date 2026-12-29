# Configuration

This page lists every setting of the worker and of the panel, where they read settings from, how the data and secrets
paths are resolved, and the format of the secrets file. The settings of the worker are in
`src/Cade.Worker/appsettings.json` and those of the panel in `src/Cade.Panel/panelsettings.json`, both under the section
`Cade`, one nested section for each module. Each section is bound to one options class that names it in a constant,
`SectionName`, or `AgentSectionName`, `ReviewSectionName`, `PlanSectionName`, `SweepSectionName` and
`TriageSectionName` for the five sections of `AgentProfileOptions`. Creating the secrets is described in
[Setup](setup.md).

## Settings

`appsettings.json` is copied to the output directory by `src/Cade.Worker/Cade.Worker.csproj`. Any key can be
overridden with an environment variable that has the prefix `Cade__` and one `__` for each level, for example
`Cade__Agent__MaxBudgetUsd=0.01`. This is the standard .NET configuration naming.

The five values of a role section, which are `Model`, `Effort`, `MaxTurns`, `MaxBudgetUsd` and `TimeoutSeconds`, are the
default of its role. A stored row of `role_settings` that passes the rule replaces all five for the runs that start after
it was stored, see [Role settings](../architecture/role-settings.md#the-values-in-force). So a change of the file or of
an environment variable does not reach the runs of a role that has such a row. The owner stores such a row on the page
Settings of the panel, see [Setup](setup.md#the-settings-of-the-agents).

| Key | Default | Meaning |
|---|---|---|
| `Cade:Agent:Model` | `claude-sonnet-5-6` | The model passed to `claude --model` |
| `Cade:Agent:Effort` | `high` | The value of `claude --effort` |
| `Cade:Agent:MaxTurns` | `30` | The value of `claude --max-turns` |
| `Cade:Agent:MaxBudgetUsd` | `2` | The value of `claude --max-budget-usd`, in US dollars |
| `Cade:Agent:TimeoutSeconds` | `2400` | How long one agent run may take before it is stopped. The default was 1200 and is now 2400, so that one full `cade-check` and the agent's own work fit in one session |
| `Cade:Review:Model` | `claude-sonnet-5-6` | The model of the reviewer, passed to `claude --model` for a review run |
| `Cade:Review:Effort` | `high` | The value of `claude --effort` for a review run |
| `Cade:Review:MaxTurns` | `15` | The value of `claude --max-turns` for a review run |
| `Cade:Review:MaxBudgetUsd` | `1` | The value of `claude --max-budget-usd` for a review run, in US dollars |
| `Cade:Review:TimeoutSeconds` | `600` | How long one review run may take before it is stopped |
| `Cade:Plan:Model` | `claude-opus-5-6` | The model of the planner, passed to `claude --model` for a plan run |
| `Cade:Plan:Effort` | `high` | The value of `claude --effort` for a plan run |
| `Cade:Plan:MaxTurns` | `40` | The value of `claude --max-turns` for a plan run |
| `Cade:Plan:MaxBudgetUsd` | `3` | The value of `claude --max-budget-usd` for a plan run, in US dollars |
| `Cade:Plan:TimeoutSeconds` | `1800` | How long one plan run may take before it is stopped |
| `Cade:Sweep:Model` | `claude-sonnet-5-6` | The model of the sweep, passed to `claude --model` for a sweep run |
| `Cade:Sweep:Effort` | `high` | The value of `claude --effort` for a sweep run |
| `Cade:Sweep:MaxTurns` | `40` | The value of `claude --max-turns` for a sweep run |
| `Cade:Sweep:MaxBudgetUsd` | `4` | The value of `claude --max-budget-usd` for a sweep run, in US dollars |
| `Cade:Sweep:TimeoutSeconds` | `1800` | How long one sweep run may take before it is stopped |
| `Cade:Triage:Model` | `claude-sonnet-5-6` | The model of the triage, passed to `claude --model` for a triage run |
| `Cade:Triage:Effort` | `high` | The value of `claude --effort` for a triage run |
| `Cade:Triage:MaxTurns` | `25` | The value of `claude --max-turns` for a triage run |
| `Cade:Triage:MaxBudgetUsd` | `2` | The value of `claude --max-budget-usd` for a triage run, in US dollars |
| `Cade:Triage:TimeoutSeconds` | `1200` | How long one triage run may take before it is stopped |
| `Cade:Sandbox:Image` | `cade/sandbox:2.1.356` | The sandbox image that runs Claude Code |
| `Cade:Sandbox:MemoryBytes` | `4294967296` | The memory limit of the sandbox container, 4 GiB |
| `Cade:Sandbox:Cpus` | `2` | The CPU limit of the sandbox container |
| `Cade:Docker:ProxyUrl` | `http://cade-proxy:3128` | The proxy the sandbox uses for outbound traffic |
| `Cade:Docker:ProxyContainer` | `cade-proxy` | The container that `CreateNetworkAsync` attaches to every run network, see [Sandbox runtime](../architecture/sandbox-runtime.md#run-networks) |
| `Cade:Storage:DataRoot` | empty | The folder for mirrors, workspaces, git directories, archives and runs. Empty means the default below |
| `Cade:Storage:SecretsFile` | empty | The path of the secrets file. Empty means the default below |
| `Cade:Storage:PostgresEnvFile` | empty | The path of the database password file. Empty means the default below |
| `Cade:Harness:Path` | `harness` | The harness folder that is mounted into the sandbox. The run record stores a version stamp of it |
| `Cade:GitHub:CloneUrlTemplate` | `https://github.com/{0}.git` | A `string.Format` template that `GitHubRepositoryHost` fills in. `{0}` is replaced with `<owner>/<name>` |
| `Cade:GitHub:ApiBaseUrl` | `https://api.github.com/` | The base address of the GitHub API that `GitHubClients` gives every Octokit client of `GitHubRepositoryHost` and `GitHubItemHost` |
| `Cade:Postgres:ConnectionString` | `Host=127.0.0.1;Port=55432;Database=cade;Username=cade` | The Npgsql connection string of the queue database, which the [panel](#the-panel) reads too. It holds no password, which comes from the database password file, see [Database](../architecture/database.md#configuration) |
| `Cade:Telemetry:OtlpEndpoint` | empty | The address that spans and metrics are exported to with OTLP over gRPC. Empty turns the export off, see [Telemetry](../architecture/telemetry.md#configuration) |
| `Cade:Spans:RetentionDays` | `0` | Above 0 the finished spans are kept in the table `spans`, and the rows that started longer ago than that many days are deleted with the first batch of a UTC day or after a start. 0 keeps no span and deletes no row that exists, see [Telemetry](../architecture/telemetry.md#where-a-span-goes) |
| `Cade:Kafka:BootstrapServers` | empty | The Kafka brokers that run events are sent to and that the [panel](#the-panel) reads them from, a list of `host:port` entries with commas. Empty turns the publishing and the reading off, see [Run events](../architecture/run-events.md#configuration) |
| `Cade:Queue:Concurrency` | `2` | The number of queue slots, so the number of tasks that run at once |
| `Cade:Queue:LeaseSeconds` | `60` | How long a claim or a renewal holds a task |
| `Cade:Queue:RenewSeconds` | `20` | How often a lease is renewed. It must be below `LeaseSeconds` |
| `Cade:Queue:ReaperPollSeconds` | `30` | How often the reaper takes back tasks whose lease expired |
| `Cade:Queue:PollSeconds` | `2` | How long an idle slot and the outbox dispatcher wait before they look again |
| `Cade:Queue:MergePollSeconds` | `60` | How often the merge observer reads the pull requests of delivered tasks |
| `Cade:Delivery:ExternalReviewWindowMinutes` | `15` | How many minutes after a delivery the external reviewers of the project policy may write on the pull request before CADE reads it once, see [Task pipeline](../architecture/task-pipeline.md#the-external-review-round) |
| `Cade:Intake:PollSeconds` | `60` | How often the issue poller reads the owner's issues. It must be at least 30 |
| `Cade:Intake:Repositories` | empty | The repositories whose issues the issue poller reads. Each entry has `Repository` as `<owner>/<name>` and `BaseBranch`, which is `main` by default. With no entry the worker starts no issue poller, no night loop and no repository copier |
| `Cade:RepositoryCopy:PollSeconds` | `0` | How long the worker waits after each pass that copies the repositories of `Cade:Intake:Repositories` into the database. 0 starts no copier, and otherwise it must be from 30 to 3600 |
| `Cade:Night:WindowStart` | `01:00` | When the night window opens, as `HH:mm`, see [The night window](#the-night-window) |
| `Cade:Night:WindowEnd` | `05:00` | When the night window closes, as `HH:mm`. The check before each night run refuses the run at or after it. A triage lists the open issues after its check, so it can start a moment later |
| `Cade:Night:MaxCostUsdPerNight` | `30` | No night run starts once the runs started in the night have cost this much over all repositories, in US dollars. A run without a reported cost counts with its budget |
| `Cade:Night:MaxRunsPerNight` | `3` | No night run starts once this many runs were started in the night over all repositories |
| `Cade:Night:PollSeconds` | `300` | How often the night loop looks at the clock |

The `Cade:Queue`, `Cade:Delivery` and `Cade:Night` values are explained in [Worker](../architecture/worker.md#configuration) and the `Cade:Intake` values in
[Intake](../architecture/intake.md#configuration). The `Cade:RepositoryCopy` value is explained in
[Repository copy](../architecture/repository-copy.md#configuration). An entry of the list is set with an index, for example
`Cade__Intake__Repositories__0__Repository=Zambrzyckii/Claushh`.

### The night window

The two times are local times of the worker's process. The worker runs on the host and not in a container, so its time zone
is that of the host, unless the variable `TZ` of the process names another one. The start belongs to the window and the end
does not. A start after the end makes a window that crosses midnight, for example `22:00` to `04:00`.

Each end follows the clock of its own moment. A clock change inside the window makes it an hour longer or shorter, and it
still opens and closes at the times you set. A time that the change skips becomes the first time after the gap. With a
change from 02:00 to 03:00, `02:30` means 03:00. A window that lies inside the skipped hour does not open that night. A
time that the change repeats means its second pass.

The caps are checked before a run starts. A run that has started may pass `MaxCostUsdPerNight` by its own budget, which is
`Cade:Sweep:MaxBudgetUsd` or `Cade:Triage:MaxBudgetUsd` while the role has no stored row that passes the rule, and it may
end after the window closed. A run that reports no cost, because it timed out or died with the worker, counts with that
whole budget. With the default budgets of 4 USD for a sweep and 2 USD for a triage, three runs add up to at most 12 USD,
so the run cap ends a night first and the cost cap counts only when you raise `MaxRunsPerNight` or a budget.

The section `Logging` is the standard .NET logging configuration. The default level is `Information`, and
`Microsoft` is `Warning`. `Logging:Console:FormatterName` is `simple`, and the formatter option `IncludeScopes` is
`true`, so every console entry shows its log scopes on a line of its own, above the message. Without `FormatterName` the
console provider reads the older `Logging:Console:IncludeScopes` and ignores the formatter option. An entry written
during a task carries the scope `Task <task id> attempt <n>`, and one written during a run also carries
`Run <run id> task <task id>`. The console writes every level to stderr.

## Configuration sources

The worker reads two sources and nothing else. The file `appsettings.json` next to the program is read first, and the
process environment variables follow, so a `Cade__...` variable wins over the file. The worker does not read
`appsettings.<environment>.json`, user secrets, `DOTNET_` variables or command-line arguments as settings.

`Host.CreateEmptyApplicationBuilder` in `src/Cade.Worker/Program.cs` creates a host without defaults, and
`AddCommand` in `src/Cade.Worker/Hosting/CommandHostExtensions.cs` adds the two sources. It adds them only
when the command line is valid, so a usage error never turns into a configuration error. A malformed
or unreadable `appsettings.json` makes the command exit with code 3 and print the message of the file provider.

Each module reads its own section, through an extension method on `IServiceCollection`.

| Extension | Project | Section |
|---|---|---|
| `AddCadeApplication` | `Cade.Application` | `Cade:Agent`, `Cade:Review`, `Cade:Plan`, `Cade:Sweep`, `Cade:Triage`, `Cade:Sandbox`, `Cade:Night`, `Cade:Spans` |
| `AddCadeQueue` | `Cade.Application` | `Cade:Queue`, `Cade:Delivery` |
| `AddCadeIntake` | `Cade.Application` | `Cade:Intake` |
| `AddCadeRepositoryCopy` | `Cade.Application` | `Cade:RepositoryCopy` |
| `AddDockerSandbox` | `Cade.Adapters.Docker` | `Cade:Docker` |
| `AddFileStorage` | `Cade.Adapters.Local` | `Cade:Storage` |
| `AddGitHarness` | `Cade.Adapters.Local` | `Cade:Harness` |
| `AddGitHubDelivery` | `Cade.Adapters.GitHub` | `Cade:GitHub` |
| `AddPostgres` | `Cade.Adapters.Postgres` | `Cade:Postgres` |
| `AddOpenTelemetryExport` | `Cade.Adapters.OpenTelemetry` | `Cade:Telemetry`, `Cade:Spans` |
| `AddKafkaRunEvents` | `Cade.Adapters.Kafka` | `Cade:Kafka` |

`AddClaudeCodeAgent`, `AddGitWorkspaces` and `AddMirrorLock` read no section.

## The panel

The panel is a process of its own with its own file, `src/Cade.Panel/panelsettings.json`, which is copied next to its
executable. It reads that file and then the environment, with the names above, so one variable such as
`Cade__Kafka__BootstrapServers` sets a value for whichever of the two processes it is set for.

The section `Cade:Panel` belongs to the panel alone.

| Key | Default | Meaning |
|---|---|---|
| `Cade:Panel:Port` | `18080` | The port on the loopback address, from 1024 to 65535 |
| `Cade:Panel:NightRunLimitSeconds` | `1800` | The lower bound of the night run limit, above 0. The panel takes the longest of this key and of the time limits in force of the sweep and the triage, see [The night run limit](../architecture/panel.md#the-night-run-limit) |
| `Cade:Panel:ClientRoot` | empty | The folder of the built client. Empty means `wwwroot` next to the executable |

The panel is a second reader of `Cade:Postgres` and `Cade:Kafka`, and it reads `Cade:Storage` and `Logging`. See
[Panel](../architecture/panel.md#configuration).

## Validation

Every section is validated before the host starts, and so before the task file is read. All three commands validate the
same sections. A value that breaks a rule makes the command print the message on stderr and exit with code 3, and nothing
else runs. When several values break a rule, every message is printed. The messages of one section share a line, as in the
output `Cade:Agent:MaxTurns must be at least 1.; Cade:Agent:MaxBudgetUsd must be above 0.`, and each section with a broken
rule gets its own line.

A value that cannot be converted to the type of its option, such as `abc` for `Cade:Agent:MaxTurns`, never reaches
these rules. The command still exits with code 3 and creates no run directory. It prints one line, the message of the
binder followed by the section that cannot be read,
`Failed to convert configuration value 'abc' at 'Cade:Agent:MaxTurns' to type 'System.Int32'. Cade:Agent cannot be read.`,
and no stack trace. The rule messages of other options are not printed in that case. Every module registers its options
with `AddValidatedOptions` in `src/Cade.Application/Composition/OptionsExtensions.cs`, which binds the section when the
options are first read and turns the binder's `InvalidOperationException` into an `InvalidInputException`, so the
command host prints it like any other input error. `Unconvertible_value_prints_one_line_and_exits_3` pins the start of
the line and `Unconvertible_value_names_its_section` the whole line.

The rule of the five role sections lives in `RoleValueChecks` in `src/Cade.Application/Agents/RoleSettings/`. A budget is
at most 1000 US dollars and a time limit at most 86400 seconds, which is 24 hours.

| Key | Rule |
|---|---|
| `Cade:Agent:Model` | not empty |
| `Cade:Agent:Effort` | one of `low`, `medium`, `high`, `xhigh`, `max`, in lower case |
| `Cade:Agent:MaxTurns` | at least 1 |
| `Cade:Agent:MaxBudgetUsd` | above 0 and at most 1000 |
| `Cade:Agent:TimeoutSeconds` | at least 1 and at most 86400 |
| `Cade:Review:Model` | not empty |
| `Cade:Review:Effort` | one of `low`, `medium`, `high`, `xhigh`, `max`, in lower case |
| `Cade:Review:MaxTurns` | at least 1 |
| `Cade:Review:MaxBudgetUsd` | above 0 and at most 1000 |
| `Cade:Review:TimeoutSeconds` | at least 1 and at most 86400 |
| `Cade:Plan:Model` | not empty |
| `Cade:Plan:Effort` | one of `low`, `medium`, `high`, `xhigh`, `max`, in lower case |
| `Cade:Plan:MaxTurns` | at least 1 |
| `Cade:Plan:MaxBudgetUsd` | above 0 and at most 1000 |
| `Cade:Plan:TimeoutSeconds` | at least 1 and at most 86400 |
| `Cade:Sweep:Model` | not empty |
| `Cade:Sweep:Effort` | one of `low`, `medium`, `high`, `xhigh`, `max`, in lower case |
| `Cade:Sweep:MaxTurns` | at least 1 |
| `Cade:Sweep:MaxBudgetUsd` | above 0 and at most 1000 |
| `Cade:Sweep:TimeoutSeconds` | at least 1 and at most 86400 |
| `Cade:Triage:Model` | not empty |
| `Cade:Triage:Effort` | one of `low`, `medium`, `high`, `xhigh`, `max`, in lower case |
| `Cade:Triage:MaxTurns` | at least 1 |
| `Cade:Triage:MaxBudgetUsd` | above 0 and at most 1000 |
| `Cade:Triage:TimeoutSeconds` | at least 1 and at most 86400 |
| `Cade:Sandbox:Image` | an image reference without whitespace |
| `Cade:Sandbox:MemoryBytes` | above 0 |
| `Cade:Sandbox:Cpus` | above 0 |
| `Cade:Docker:ProxyUrl` | an absolute `http` URL |
| `Cade:Docker:ProxyContainer` | not empty |
| `Cade:Storage:DataRoot`, `SecretsFile`, `PostgresEnvFile` | empty, or an absolute path |
| `Cade:Harness:Path` | not empty |
| `Cade:GitHub:CloneUrlTemplate` | contains `{0}` |
| `Cade:GitHub:ApiBaseUrl` | an absolute `https` URL |
| `Cade:Queue:Concurrency`, `LeaseSeconds`, `RenewSeconds`, `ReaperPollSeconds`, `PollSeconds`, `MergePollSeconds` | at least 1, and `RenewSeconds` below `LeaseSeconds` |
| `Cade:Delivery:ExternalReviewWindowMinutes` | at least 1 |
| `Cade:Intake:PollSeconds` | at least 30 |
| `Cade:Intake:Repositories` | each `Repository` is `<owner>/<name>`, each `BaseBranch` has no whitespace or control character, and no repository is listed twice, whatever the letter case |
| `Cade:Night:WindowStart`, `WindowEnd` | a time written as `HH:mm`, and the two differ |
| `Cade:Night:MaxCostUsdPerNight` | above 0 |
| `Cade:Night:MaxRunsPerNight` | at least 1 |
| `Cade:Night:PollSeconds` | at least 60 |
| `Cade:Postgres:ConnectionString` | not empty, a valid Npgsql connection string, and without a password |
| `Cade:Telemetry:OtlpEndpoint` | empty, or an absolute `http` or `https` URL |
| `Cade:Spans:RetentionDays` | a whole number from 0 to 3650 |
| `Cade:Kafka:BootstrapServers` | empty, or a list with commas of `host:port` entries, each with a host, a port from 1 to 65535 and no scheme or space. An IPv6 address stands in brackets |

An empty `Cade:Storage` value selects the default path, see [Paths](#paths), so only a value that is set must be
absolute. `Cade:Harness:Path` may be relative.

## Retired keys

Earlier versions of the worker read flat keys such as `Cade:MaxBudgetUsd`. The worker ignores a key it does not know,
so an old override would silently leave the default in place. For that reason the command checks the configuration
before the host starts. For every retired key that is set, even to an empty value, in `appsettings.json` or as an
environment variable, it prints
`configuration key 'Cade:<old>' was renamed to 'Cade:<new>', set Cade__<new with __> instead.` and then exits with code 3.
It reports every retired key that is set, one line each in the order of the table below, so one run shows all of them.
`RetiredConfigurationKeys` in `src/Cade.Worker/Hosting/RetiredConfigurationKeys.cs` holds the table.
A removed key has no new name. For it the command prints
`configuration key 'Cade:<old>' is no longer used, <reason>. Remove Cade__<old with __>.` and the lines of removed keys
come after the lines of renamed keys.

| Retired | New |
|---|---|
| `Cade:Image` | `Cade:Sandbox:Image` |
| `Cade:MemoryBytes`, `Cade:Cpus` | `Cade:Sandbox:MemoryBytes`, `Cade:Sandbox:Cpus` |
| `Cade:Model`, `Cade:MaxTurns`, `Cade:MaxBudgetUsd`, `Cade:TimeoutSeconds` | the same names under `Cade:Agent` |
| `Cade:ProxyUrl` | `Cade:Docker:ProxyUrl` |
| `Cade:DataRoot`, `Cade:SecretsFile` | the same names under `Cade:Storage` |
| `Cade:HarnessPath` | `Cade:Harness:Path` |
| `Cade:CloneUrlTemplate` | `Cade:GitHub:CloneUrlTemplate` |
| `Cade:Queue:ReaperSeconds` | `Cade:Queue:ReaperPollSeconds` |

| Removed | Reason |
|---|---|
| `Cade:Network`, `Cade:Docker:Network` | every run gets its own network |

## Paths

`StorageLayout.Resolve(options, environment)` in `Cade.Adapters.Local` turns a `StorageOptions` into the paths the
worker uses. It reads the environment from the dictionary it is given, so a test never depends on the process
environment. An empty environment variable counts as unset. `HarnessLayout.ResolvePath(options, currentDirectory)` in the
same project resolves the harness path.

| Path | Rule |
|---|---|
| `DataRoot` | `Cade:Storage:DataRoot` when it is not empty, else `$XDG_DATA_HOME/cade`, else `$HOME/.local/share/cade` |
| `SecretsFile` | `Cade:Storage:SecretsFile` when it is not empty, else `$XDG_CONFIG_HOME/cade/secrets.env`, else `$HOME/.config/cade/secrets.env` |
| `PostgresEnvFile` | `Cade:Storage:PostgresEnvFile` when it is not empty, else `$XDG_CONFIG_HOME/cade/postgres.env`, else `$HOME/.config/cade/postgres.env` |
| `HarnessPath` | `Cade:Harness:Path`, made absolute against the current directory when it is relative |
| `Mirrors` | `<DataRoot>/mirrors` |
| `Workspaces` | `<DataRoot>/workspaces` |
| `GitDirs` | `<DataRoot>/gitdirs`, one bare repository `<runId>.git` per run, owned by the orchestrator |
| `Archives` | `<DataRoot>/kept`, one archive `<runId>.tar` per workspace that a run archived |
| `Runs` | `<DataRoot>/runs` |

`StorageLayout.EnsureDataRoot` creates `DataRoot` with mode 0700 before the worker writes under it, and it sets an
existing `DataRoot` to 0700 when the group or others hold any permission bit. The folders below it are created with the
usual mode and stay out of reach behind that root.

`Resolve` throws `InvalidInputException` when a default is needed and neither the XDG variable nor `HOME` is
set. Both locations are outside the repository, which is public and must hold no secrets.

`scripts/preflight.sh` and `scripts/scan-transcript.sh` resolve the two paths with the same rules. `cade_data_root`
and `cade_secrets_file` in `scripts/lib/secrets.sh` read `Cade__Storage__DataRoot` and `Cade__Storage__SecretsFile` in place of the
options, then the XDG variable, then `HOME`. An empty variable counts as unset. Setting the override variables moves
the worker and both scripts to the same files.

## Secrets file

`ISecretStore.Read()` returns a `SecretSet` with one `Secret` for each key that was registered. `SecretsFileStore` in
`Cade.Adapters.Local` implements the port for a file. Its constructor takes the path and the list of `RequiredSecret`,
and `AddClaudeCodeAgent` and `AddGitHubDelivery` register the two keys below. The key names are held by `ClaudeCodeSecretKeys` in
`Cade.Adapters.ClaudeCode` and `GitHubSecretKeys` in `Cade.Adapters.GitHub`. A `SecretKey` accepts uppercase ASCII
letters, digits and `_`, and starts with a letter. A `Secret` never has an empty value.

The `ToString()` of a `Secret` returns `<KEY>(***)` and the one of a `SecretSet` returns `SecretSet(***)`, so a value
does not reach a log through string formatting. `SecretSet.Redact` replaces every value in a text with `***`, and then every token of a known format, which is `sk-ant-`, `ghp_`, `gho_`, `ghu_`, `ghs_`, `ghr_` and `github_pat_` followed by enough characters, see [Run records](../architecture/run-records.md#redaction).

| Key | Held by | Holds |
|---|---|---|
| `CLAUDE_CODE_OAUTH_TOKEN` | `ClaudeCodeSecretKeys.OAuthToken` | The token from `claude setup-token` |
| `CADE_GITHUB_TOKEN` | `GitHubSecretKeys.Token` | The fine-grained GitHub token |

The format is one `KEY=VALUE` per line.

- Blank lines and lines that start with `#` are skipped, and so is a line without `=`.
- The key is trimmed. The value is everything after the first `=`, trimmed, with one pair of surrounding double
  quotes removed.
- A leading UTF-8 byte order mark is dropped.
- Keys that were not registered are ignored, unless one of them is set on more than one line.
- A key that is set on more than one line is an error, also when the values are equal or one of them is empty.
  When several keys repeat, the message is about the earliest line that sets a key already set above it.
  The message names the key only when it is `CLAUDE_CODE_OAUTH_TOKEN` or `CADE_GITHUB_TOKEN`. For any other key it
  gives the two line numbers and never prints the key, because the file may hold text that is not a key name.
  Lines are counted from 1 and every line counts, blank lines and comments too.

`scripts/preflight.sh` and `scripts/scan-transcript.sh` read the file through `read_secret` and `repeated_secret_key`
in `scripts/lib/secrets.sh`, which apply the same rules line by line. `repeated_secret_key <file> [<key>...]` returns 1
and prints nothing when no key repeats. Otherwise it returns 0 and prints the first line and the repeating line, and
adds the key only when it is one of the keys given after the file. The two scripts give the names in
`CADE_SECRET_KEYS` of `deploy/cade.env`. `read_secret` returns 3 for a key that is set on more than one line. A value that is missing or
empty counts as missing. The scripts and the worker accept and reject the same files, except for three differences.
`scripts/scan-transcript.sh` does not check the file mode, so it reads a file that the worker rejects for a group or
other permission bit. A lone carriage return inside a line ends the line for the worker and not for the scripts.
Whitespace outside ASCII is trimmed by the worker, and by the scripts only when the locale counts it as space.
`SecretsParsingAgreementTests` leaves the last two inputs out and does not test the mode.

`Read` throws `InvalidInputException` when a check fails. The message names the file, a registered key or two
line numbers, and never a value.

| Check | Message names |
|---|---|
| The file does not exist | the path |
| The file cannot be read | the path and the message of the system, as `Secrets file '<path>' cannot be read: <message>.` |
| The file mode has any group or other bit set | the path, and tells to run `chmod 600` on it |
| `CLAUDE_CODE_OAUTH_TOKEN` or `CADE_GITHUB_TOKEN` is set on more than one line | the path and the key |
| Any other key is set on more than one line | the path and the two line numbers, as `sets the same key on lines 1 and 3` |
| `CLAUDE_CODE_OAUTH_TOKEN` or `CADE_GITHUB_TOKEN` is missing or empty | the path and the key |

The mode rule is the same in `is_private_file` in `scripts/lib/secrets.sh`, which only `scripts/preflight.sh` calls.
It reads `stat -L -c %a` and requires a `0` in both the group and the other digit, so `700` passes and `640` fails.
It is not a fixed `600`.

On Windows `Read` throws `PlatformNotSupportedException`, because the mode check needs Unix permissions.

## Database password file

`postgres.env` holds the password of the database that runs as `cade-postgres`, see [Database](../architecture/database.md).
It is a second file, apart from `secrets.env`, because the two have different readers. Docker Compose reads
`postgres.env` to set the password of the database server, and the Postgres module reads it to connect. The agent never
gets it, so it is not one of the run's secrets.

The file has one required key and the format of the secrets file above, and the same store reads it.

| Key | Held by | Holds |
|---|---|---|
| `POSTGRES_PASSWORD` | `PostgresSecretKeys.Password` | The password of the database user `cade` |

The default path is `$XDG_CONFIG_HOME/cade/postgres.env`, else `$HOME/.config/cade/postgres.env`, which is the folder of
`secrets.env`. Docker Compose and `scripts/preflight.sh` read the file there. `SecretsFileStore` rejects a missing file,
a file with a group or other permission bit, and a missing or repeated key, with the messages of the table in
[Secrets file](#secrets-file). `scripts/preflight.sh` checks the same things with the checks `postgres env file` and
`postgres env key`. The option that moves the path for the Postgres module is described in [Database](../architecture/database.md#configuration).

A missing file makes every `docker compose up` fail with `env file ... not found`. How to create the file is in
[Setup](setup.md#database).

## Tests

| Class | What it covers |
|---|---|
| `StorageLayoutTests` | the defaults from `HOME`, the XDG variables, explicit options and the error for a missing `HOME`, all with a fake environment dictionary |
| `HarnessOptionsTests` | the relative harness path made absolute against a given current directory, and the rule of `Cade:Harness:Path`, which refuses an empty path and accepts a relative one |
| `StorageOptionsTests` | the rule of `Cade:Storage`, a set path that is not absolute fails, and an empty or absolute one passes |
| `AgentProfileOptionsTests`, `SandboxOptionsTests`, `PostgresOptionsTests`, `GitHubOptionsTests`, `DockerSandboxOptionsTests` | each validator class alone, with the exact messages of its broken rules. The messages of a profile start with its section, which is also its options name |
| `AgentRolesTests` | the role of each run kind and the section of each role |
| `RoleValueChecksTests` | the values of `appsettings.json`, each value that `RoleValueChecks.BrokenBy` refuses, the two ceilings, and the offered models and the six decimals that `BrokenByRow` adds |
| `SecretsFileStoreTests` | the file format, the failing checks, the registered keys and the mode `700`, all with files written under a temporary directory. The tests of the format rules name the step of `read_secret` that mirrors the rule in their failure message |
| `OptionsValidationTests` | a table of bad values, which covers every rule of `Cade:Agent`, `Cade:Review`, `Cade:Sandbox`, `Cade:Docker`, `Cade:Harness` and `Cade:GitHub` except the ceilings of the role sections, two `Cade:Queue` values below 1, an empty `Cade:Postgres:ConnectionString`, a `Cade:Telemetry:OtlpEndpoint` without a scheme, a `Cade:Kafka:BootstrapServers` without a port and a `Cade:Spans:RetentionDays` below 0, each of which must exit with code 3 and name the key, the case of several bad values, and a value that cannot be converted, whose line names its section |
| `RepositoryCopyOptionsTests` | the rule of `Cade:RepositoryCopy:PollSeconds`, 0 or from 30 to 3600 |
| `IntakeOptionsTests` | the three rules of `Cade:Intake`, a poll interval below 30, a repository that is not `<owner>/<name>` and a repository listed twice, each with exit code 3 |
| `CommandLineTests` | the retired-key checks, a value that cannot be converted, a malformed or unreadable `appsettings.json`, the console scopes, printed by the real console logger under the shipped `appsettings.json`, and the two configuration sources |

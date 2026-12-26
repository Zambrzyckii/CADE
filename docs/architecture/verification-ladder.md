# Verification ladder

## Purpose

The verification ladder decides whether a committed change may reach delivery. The first five items below are the rungs
that `VerificationLadder` evaluates, in this order. The sixth is the reviewer session that `ReviewingStage` starts after
them.

1. The project checks, which are the commands of the target project, such as its build and its tests.
2. The integrity checks, which look at how the change treats tests and configuration.
3. The pull request size limit.
4. The specification gate.
5. The architecture rung.
6. A reviewer session with fresh context.

The order goes from the checks a machine decides to the check that costs a model session. The first five rungs all run on
every pass, in this order, and a failed rung does not stop the next one. The report therefore lists every failure at
once. The reviewer runs only when no rung failed. A rung that is `Recorded` or `Skipped` does not hold it back.

The page covers the files that configure the rungs, which are read before a run starts, the verifier run, which executes
the checks of the first and the fifth rung in containers, the five rungs that are evaluated over that evidence, the
project checks, the integrity checks, the size limit, the specification gate and the architecture rung, and the three
task stages that drive them. `VerifyingStage` runs the deterministic rungs, `ReviewingStage` runs the reviewer and
`FixingStage` starts a fix run when either fails, see [Task pipeline](task-pipeline.md#verifying-reviewing-and-fixing).

## How it works

### Project files

Each target project has two files in its harness folder, see [Harness](harness.md). The folder name is the project that
`harness/projects.json` gives for the repository, see [Harness](harness.md#router).

| File | Content | When it is missing |
|---|---|---|
| `harness/projects/<project>/verifiers.json` | The checks, the test file patterns, the size limit, the integrity markers, the optional specification rules and the optional review rules | An error, because every project needs checks |
| `harness/projects/<project>/sidecars.json` | The services that the checks need, such as a database | No sidecars |

`IHarness.ReadVerification` returns a `VerificationRules` and `IHarness.ReadSidecars` returns a list of
`SidecarDefinition`. `GitHarness` in `src/Cade.Adapters.Local/Harness/` implements both. It finds the paths through
`HarnessLayout` and gives the text to `VerificationFileParser` in `Harness/Verification/` or to `SidecarsFileParser` in
`Harness/Sidecars/`. Each deserializes it through `ProjectFiles`, validates it and maps it to the records.
JSON is parsed only in that adapter, and the records live in `Cade.Application/Verification/` and its `Changes/`,
`Checks/`, `Diff/` and `Ladder/` subfolders.

Two callers read the files. `EnqueueCommand` reads them after the project instructions, so a broken file is reported by
`cade enqueue` with exit 3 and no task is inserted. `RunPreparation` reads them in the same order and puts them into the
`PreparedRun` as `VerificationRules` and `Sidecars`, so a broken file fails before the run exists.

The internal document classes in `Harness/Verification/` and `Harness/Sidecars/`, one file each, are read with camel
case names. An unknown key, a key of the wrong type, a `null` where a value is required and a missing required key are
`JsonException`s. A `null` inside a list or as a value of `environment` is not, so `ProjectFiles` rejects the first and
`SidecarsFileParser` the second before the list is used. `ProjectFiles` turns every error into an
`InvalidInputException` with the message `Harness file '<path>' is invalid, <rule>.`

#### Path patterns

A `PathGlob` is a pattern over repository paths that use `/`. It matches the whole path, case-sensitive.

| Part | Matches |
|---|---|
| `**` as a whole segment | Zero or more whole segments |
| `*` | Any run of characters inside one segment |
| `?` | One character inside one segment |
| Any other character | Itself |

`tests/**` matches `tests/a/b.cs`, `**/*.md` matches `README.md` and `docs/a/b.md`, and `*.md` does not match
`docs/a.md`. `PathGlob.Parse` rejects a pattern that is empty, starts with `/`, contains `\`, has an empty segment, a `.`
segment or a `..` segment, or has `**` inside a longer segment. The message is `Path pattern '<pattern>' is invalid,
<rule>.` The files below use the same text as their rule, without the final dot.

#### `verifiers.json`

| Key | Content |
|---|---|
| `verifiers` | Required. A list of checks, `{ "name", "run", "timeoutSeconds" }` |
| `architecture` | Optional. A list of checks of the same shape for the architecture rung |
| `testFiles` | Required. Patterns of the test files |
| `sizeLimit` | Required. `productionFiles`, `productionLines`, `testFiles` and `testLines`, and the optional `ignored` patterns |
| `integrity` | Required. `testCaseMarkers`, `skipMarkers`, `assertionMarkers` and `configFiles`, all required |
| `specification` | Optional. `scenarios` and `driver` patterns and the `pendingFile` path, all required inside it |
| `review` | Optional. The three optional pattern lists `shownInFull`, `notShown` and `packageLocks`, which decide what the reviewer sees of the files that `sizeLimit.ignored` leaves out, see [The diff the reviewer gets](#the-diff-the-reviewer-gets) |

`VerificationRules.Architecture` is empty and `Specification` is `null` when the file leaves them out. `VerificationRules.Review` is a `ReviewDiffRules` with three empty lists when the file has no `review` object or leaves a list out. The review rules only change the text of the reviewer's diff. `SizeLimitRung` and the routine `maxLines` of the policy never read them.

| Rule | Message after `is invalid, ` |
|---|---|
| The text is not JSON or breaks the shape | `it is not valid JSON: <message of the JsonException>` |
| `verifiers` is empty | `verifiers must hold at least one check` |
| A check name is not lowercase words joined by `-`, or has more than 40 characters | `check name '<n>' must be lowercase words joined by '-' and at most 40 characters` |
| A name occurs twice in `verifiers` and `architecture` together | `check name '<n>' is used twice` |
| A check has no command | `check '<n>' needs a run command` |
| A timeout is outside 1 to 7200 | `check '<n>' timeoutSeconds must be between 1 and 7200` |
| A size limit value is below 1 | `sizeLimit values must be at least 1` |
| A marker list holds an empty string | `<list> must not hold an empty marker`, where `<list>` is `testCaseMarkers`, `skipMarkers` or `assertionMarkers` |
| `pendingFile` is empty, absolute, holds `\` or has a `..` segment | `specification pendingFile must be a relative path without '..'` |
| `pendingFile` matches a `scenarios` or `driver` pattern | `specification pendingFile must not match a scenario or driver pattern` |
| A pattern is invalid | The `PathGlob` message |
| A list holds `null` | `it is not valid JSON: The JSON value could not be converted to <list type>. Path: <path> \| LineNumber: <line> \| BytePositionInLine: <byte>`, where `<list type>` is the .NET type of the list and `<path>` its JSON path, such as `$.verifiers`, `$.testFiles` or `$.integrity.skipMarkers` |

The check name follows the rule of `Slug`, with the extra limit of 40 characters.

#### `sidecars.json`

The file has one key, `sidecars`, a required list. Every sidecar has these keys.

| Key | Content |
|---|---|
| `name` | Lowercase words joined by `-` |
| `image` | An image reference with a tag |
| `environment` | Optional. The environment variables of the container |
| `ready` | The command that reports the service ready, as a list of arguments |
| `tmpfs` | Optional. The absolute paths that are mounted as tmpfs |
| `memoryBytes` and `cpus` | The limits, as `ResourceLimits` |
| `connection` | Required. `variable` is the name of the variable that holds the connection string and `value` is the string |

The text `{password}` is the constant `SidecarDefinition.PasswordPlaceholder`. The reader keeps it as written in
`environment` and in `connection.value`. `RunEnvironment` replaces it with a random password for each run, see
[Sandbox runtime](sandbox-runtime.md#sidecars).

| Rule | Message after `is invalid, ` |
|---|---|
| The text is not JSON or breaks the shape | `it is not valid JSON: <message of the JsonException>` |
| A name is not lowercase words joined by `-` | `sidecar name '<n>' must be lowercase words joined by '-'` |
| A name occurs twice | `sidecar name '<n>' is used twice` |
| The image has no tag, or is empty or holds a space | `sidecar '<n>' image must name a tag` |
| `ready` is empty | `sidecar '<n>' needs a ready command` |
| A `tmpfs` path does not start with `/` | `sidecar '<n>' tmpfs paths must be absolute` |
| `memoryBytes` or `cpus` is missing or not above 0 | `sidecar '<n>' needs memoryBytes and cpus above 0` |
| The variable is not made of upper-case letters, digits and `_`, or is reserved | `sidecar '<n>' variable must be upper-case letters, digits and '_' and must not start with CADE_, CLAUDE_ or ANTHROPIC_ or end with _PROXY and must not be BASH_DEFAULT_TIMEOUT_MS or BASH_MAX_TIMEOUT_MS` |
| Two sidecars use one variable | `variable '<v>' is used twice` |
| `sidecars`, or `ready` or `tmpfs` of a sidecar, holds `null` | `it is not valid JSON: The JSON value could not be converted to <list type>. Path: <path> \| LineNumber: <line> \| BytePositionInLine: <byte>`, where `<path>` is `$.sidecars` or the path of the list in its sidecar, such as `$.sidecars[0].ready` |
| `environment` of a sidecar holds a `null` value | `sidecar '<n>' environment must not hold null` |

The reserved names are kept in three lists in `SidecarsFileParser`, the prefixes, the suffixes and the exact names.
They keep a sidecar variable from taking a name that CADE, Claude Code or the proxy settings use. The exact names are
`BASH_DEFAULT_TIMEOUT_MS` and `BASH_MAX_TIMEOUT_MS`, which the agent command sets, see [Agent run](agent-run.md#runner).

#### Claushh

`harness/projects/claushh/verifiers.json` holds four checks.

| Check | Command | Timeout |
|---|---|---|
| `backend-build` | `dotnet build Claushh.slnx` | 600 s |
| `backend-tests` | `dotnet test --solution Claushh.slnx` | 1200 s |
| `web-tests` | `cd web && npm ci && npx ng test --watch=false` | 900 s |
| `web-build` | `cd web && npm run build` | 600 s |

| Value | Reason |
|---|---|
| `dotnet test --solution` | The `global.json` of Claushh selects Microsoft.Testing.Platform, where `dotnet test` takes a solution only through `--solution`. A positional `Claushh.slnx` fails at once. |
| `testFiles` of `tests/**`, `web/src/**/*.spec.ts` and `web/e2e/**` | These are the places where Claushh keeps tests. |
| 6 production files and 200 lines, 6 test files and 400 lines | The Claushh tests are integration tests with long arrange sections, so a change of 200 lines needs up to twice as many test lines. |
| `ignored` of `web/package-lock.json` and `src/Data/Migrations/**` | A lock file and a generated migration change by hundreds of lines with no code to review. |
| `review` of `shownInFull` for `src/Data/Migrations/**`, `notShown` for `*.Designer.cs` and `*ModelSnapshot.cs` in that folder, and `packageLocks` for `web/package-lock.json` | The reviewer must still read the hand-written migration in full, and the two generated companions of a migration add nothing to it. A lock file reaches the reviewer as a list of packages that changed. |
| Markers such as ` it(` and ` test(` start with a space | The marker is a literal substring, so ` it(` does not match `submit(`. |
| `web/.npmrc` is a config file | It sets the Node options of every npm script, the test run included. |

`harness/projects/claushh/sidecars.json` holds one sidecar, `postgres`, from the image `postgres:17.11`, which is the
value of `POSTGRES_IMAGE` in `deploy/cade.env`. A test compares the two. It has 512 MiB of memory and one CPU, and its
connection string goes into the variable `CLAUSHH_TEST_DATABASE`.

| Value | Reason |
|---|---|
| `tmpfs` of `/var/lib/postgresql/data` | The data of a test database is not kept. |
| `ready` with `-h 127.0.0.1` | The init server of the image listens only on the Unix socket, so a check without the host reports ready before the real server runs. |

### Running the checks

The agent runs the checks of `verifiers.json` and `architecture` with `/harness/bin/cade-check`, see
[Harness](harness.md#cade-check). The script takes everything from `/workspace`, `/harness` and the variable
`CADE_PROJECT`, and it needs no secret. A verifier container can therefore run the same command on a fresh checkout and
get the same lines and the same exit code as the agent. `SandboxRole.Verifier` and `SandboxSession` exist for it, and
`VerifierRunner` starts the containers, see below.

### Verifier runs

`VerifierRunner` in `src/Cade.Application/Verification/Checks/` runs the checks of a project against one commit. A caller gives it
a `VerifierRunRequest` with the task, the head `Workspace` of the attempt, the commit, the `VerificationRules`, the
sidecar definitions and a sequence number. It returns a `VerifierRun` with the run id and one `CheckResult` per check.

```mermaid
sequenceDiagram
    participant V as VerifierRunner
    participant W as IWorkspaceStore
    participant E as RunEnvironment
    participant S as SandboxSession
    participant O as IRunOutputStore
    V->>W: CheckOutAsync(head, commit, run)
    V->>E: OpenAsync(run, sidecars)
    V->>O: OpenAsync(run)
    loop every check of verifiers, then every architecture check
        V->>S: RunAsync(cade-check name)
        S-->>V: stdout lines, exit
    end
    V->>E: DisposeAsync
    V->>W: DeleteWorkspace(checkout)
```

| Part | Rule |
|---|---|
| Run id | `RunId.For(task id, now, RunRole.Verifier, sequence)`, which is `<task id>-<UTC yyyyMMddHHmmss>-verify-<sequence>`. A sequence below 1 throws `ArgumentOutOfRangeException`. The run has no row in `runs` and no `record.json` |
| Checkout | `IWorkspaceStore.CheckOutAsync` clones the commit from the orchestrator git directory of the head workspace, see [Git delivery](git-delivery.md). The agent's own folder is never read, so a file that the agent left uncommitted is not there |
| Environment | `RunEnvironment.OpenAsync` creates the run network and starts the sidecars. One environment serves every check of the run |
| Containers | One container per check, named `cade-run-<run id>-check-<name>` (`SandboxName.ForCheck`), with the role `Verifier`, the checkout at `/workspace`, the harness at `/harness`, the limits of `Cade:Sandbox` and the run network. The command is `/harness/bin/cade-check <name>` and there is no handoff |
| Environment variables | The variables of the sidecars, such as `CLAUSHH_TEST_DATABASE`, and `CADE_PROJECT`, plus the proxy variables that `DockerContainerFactory` adds to every container (`HTTPS_PROXY`, `HTTP_PROXY`, `NO_PROXY` and their lower case forms). `VerifierRunner` never puts the token into the command environment, so a verifier container holds none. The empty `SecretSet` that the session gets holds no value, so only the token patterns apply to the log message of a failed removal. A sidecar variable named `CADE_PROJECT` makes the run throw `InvalidOperationException` |
| Order | Every check of `verifiers`, then every check of `architecture`. A failed check does not stop the next one |
| Timeout | `timeoutSeconds` of the check plus `VerifierRunner.ContainerGrace` of 60 s. `cade-check` stops the check first, so the container timeout is only the last resort |
| Status | Exit code 0 is `Passed`, a container that ran past its timeout is `TimedOut` and any other exit is `Failed`, also for a container that was killed and has an exit code |
| Output | Every stdout and stderr line goes to the run output, see [Run records](run-records.md#files-of-a-run). `CheckResult.Output` holds the stdout lines of the check joined with a line feed, and its last 64 KiB when it is longer |
| Cleanup | The environment is disposed and the checkout is discarded also when a check throws. A failed discard is logged as a warning and not thrown |

`CheckResult` also carries the `CheckRung`, `Checks` or `Architecture`, and the exit code, which is `null` for a
container that ran past its timeout.

### Rungs

`VerificationLadder` in `src/Cade.Application/Verification/Ladder/` evaluates the rungs over one `LadderEvidence` and returns a
`VerificationReport`. The evidence holds the task, the `VerificationRules`, the `ChangeSet` from the base commit to the
head commit, `OwnChanges`, the `CheckResult` list of a verifier run and the pending scenario text at the base and at the head. On a
continued pull request `OwnChanges` is the change from the branch tip at the start of the attempt, and
otherwise it is the same `ChangeSet` as `Changes`. The integrity and the size limit rungs read `OwnChanges`
and every other rung reads `Changes`, so the owner's own commits never count against the agent. A rung
is an `ILadderRung`, a pure policy with a `Name` and an `Evaluate` method. It never throws for evidence that it does not
use. A new rung is one class and one registration line in `AddVerification`, which `AddCadeApplication` calls.

The ladder runs every rung in registration order. A failed rung does not stop the next one, because the cheap rungs cost
nothing and one fix round can then address every failure. `AddCadeApplication` registers the rungs in this order.

1. `ChecksRung`
2. `IntegrityRung`
3. `SizeLimitRung`
4. `SpecificationGateRung`
5. `ArchitectureRung`

A `RungResult` holds the rung name, a `RungStatus`, a one line `Summary`, the `Details` and the `Fired` list.

| Status | Meaning |
|---|---|
| `Passed` | The rule holds |
| `Failed` | The rule is broken. The `Details` hold the text that a fix run reads |
| `Skipped` | The project does not configure the rung |
| `Recorded` | Something fired that is stored and shown and does not block |

The summary has no `|` and no line break, because it goes into a table of the pull request and into a task reason. The
`VerificationReport` has `Passed`, which is true when no rung is `Failed`, and `Failures`, which lists the failed rungs.
`Recorded` and `Skipped` never fail a report. `VerifierRun` of the report is the run id of the verifier run that the
checks came from, or `null`.

| Rung | Rule | Result |
|---|---|---|
| `Checks` | The checks with the rung `Checks` | `Passed` with `passed: <names>`. Otherwise `Failed` with `failed: ` and `<name> (exit <code>)` or `<name> (timed out)` for each check that did not pass. A failed check with no exit code is written `<name> (no exit code)`, which a verifier run does not produce today |
| `Integrity` | The rules below | `Passed` with `no rule fired`. Otherwise `Recorded` with `rules fired: ` and the entries. Never `Failed` |
| `Size limit` | The four limits below | `Passed` with `<p> production files and <l> lines, <t> test files and <m> lines`. Otherwise `Failed` with `over the limit: ` and each exceeded value |
| `Specification gate` | How the task treats scenarios, driver code and the pending scenarios file, see below | `Skipped` with `not configured for this project` when `verifiers.json` has no `specification`. Otherwise `Passed` with a summary that names the task kind, or `Failed` with the broken rule |
| `Architecture` | The checks with the rung `Architecture` | `Skipped` with `not configured for this project` when the project has no architecture check. Otherwise as `Checks` |

A report stored before 2026-12-16 names the rung `Verification`, and the codec reads it as `Checks`.

`ChecksRung` and `ArchitectureRung` share `CheckRungResult`. The details of a failed rung hold, for each check
that did not pass, a line `### <name>` and the last 8 KiB of the output of the check, in whole lines unless one line is longer than that, and a blank line
between two checks. The cap is `ChecksRung.MaxOutputBytesPerCheck`. A fix run needs the end of the output,
where the error is, and the full output stays in the run directory.

### Integrity rules

`IntegrityRung` looks at how a change treats tests and test configuration. A change is a test file when its path or its
old path matches `testFiles`. Counts are non-overlapping occurrences of each marker per line, summed over the lines. A
marker is a literal substring, never a regular expression. An empty marker is not counted, and the project files do not
allow one.

| Rule | Fires when | Entry of `Fired` |
|---|---|---|
| `deleted-test-file` | A test file is deleted, or renamed to a path that is not a test file | `deleted-test-file (<paths>)`, with the old path of a renamed file |
| `removed-test-case` | The `testCaseMarkers` in the removed lines of test files outnumber those in the added lines | `removed-test-case (<r> removed, <a> added)` |
| `added-skip-marker` | An added line of a test file holds a `skipMarkers` entry | `added-skip-marker (<paths>)` |
| `fewer-assertions` | The `assertionMarkers` in the added lines of test files are fewer than in the removed lines | `fewer-assertions (<r> removed, <a> added)` |
| `changed-test-config` | Any change, in a test file or not, has a path or an old path that matches `configFiles` | `changed-test-config (<paths>)`, with the path that matched |

A rule fires at most once, and the entries follow the order of this table. Lines of production files are not counted.
`ItemList` in `src/Cade.Application/Verification/Changes/` writes the path lists. It shows at most 5 items and then `and <n> more`,
and it replaces `|` and line breaks in an item with `?`, because the path of a file is chosen by the agent.

`IntegrityRung.RungName` is the name `Integrity`, and the policy gate finds the rung by it. Every `Fired` entry becomes one
rule of the never-alone category `weakened-tests`, so a pull request with a fired rule needs the owner's decision, see
[Trust ladder](trust-ladder.md#never-alone-rules).

| Why | Reason |
|---|---|
| The rung records and never blocks | A test can be removed or skipped for a good reason, for example when the code it covered is gone. A rule that blocks would send the agent to hide the change. The fired rules go to the run result and the pull request body, and the owner decides |
| Markers are literal substrings | The markers run over text that an agent wrote. A literal match cannot backtrack, and a reader can predict every match. A marker such as ` it(` starts with a space so that it does not match `submit(` |
| Removed and added lines are compared as totals | An edited test shows as one removed and one added line. A rewrite with the same number of assertions then fires nothing |

### Size limit

`SizeLimitRung` keeps a change small enough for one review. The four limits come from `sizeLimit` of `verifiers.json`.
Claushh allows 6 production files and 200 lines, and 6 test files and 400 lines. Every prompt states the limit and the
rules below, see [Harness](harness.md#the-size-limit-in-the-prompts), so a new counting rule also needs its line in
`SizeLimitText`.

| Part | Rule |
|---|---|
| Ignored files | A change is left out when its path matches an `ignored` pattern and, for a renamed file, its old path matches one too. A production file moved into an ignored folder is counted, because the move hides a change that nobody reviews |
| Test file | A change whose path matches `testFiles`. Every other change is production, documentation included |
| Lines | The added lines plus the removed lines of a file. A binary file counts as a file and has 0 lines |
| Exceeded | A value above its limit. The summary lists each as `<n> production files (limit <x>)`, `<n> production lines (limit <x>)`, `<n> test files (limit <x>)` or `<n> test lines (limit <x>)`, in this order, joined by `, ` |

The details of a failed rung say that the change is over the size limit, name the exceeded values and ask for a smaller
change that still meets the task. When the task cannot be met within the limit, the agent keeps the change small and says
so in the handoff.

Tests have their own limits because a change of 200 lines of production code usually needs up to twice as many test
lines, and one test file per production file keeps the file counts equal.

### Specification gate

`SpecificationGateRung` keeps an implementation from changing the specification it is judged by. A project that works with
executable scenarios splits a feature into two pull requests. A task of the kind `spec` adds the scenarios, a driver that
skips the scenarios that are not implemented yet, and one pending line for each new scenario. A task of the kind `feature`
depends on that spec. It adds the production code, and its only change to the specification is to delete the pending lines
of its spec, which turns the scenarios on. A feature that could edit a scenario or the driver could make its own
verification pass by weakening the test, so the gate forbids it.

The gate reads two files of the evidence, `PendingAtBase` and `PendingAtHead`, which are the `FileAtCommit` reads of the
pending file at the attempt's base commit and at its head commit, and `null` when the project has no pending file. The
base text is parsed with `PendingScenarios.Parse` and the head text with
`PendingScenarios.TryParse`, see the next section, and both are compared as sets of `(task, scenario)` entries. A missing
file is an empty set. In the table, S is the `scenarios` patterns, D is the `driver` patterns and P is the `pendingFile`
path of `specification`. A changed path is the path of a
change and, for a renamed file, its old path as well. A feature therefore cannot move a scenario out of S to hide it. P is
compared as a literal path and never as a pattern.

| Task kind | Rules, checked in this order, the first broken rule is the result |
|---|---|
| `spec` | Every changed path is in S or D or is P, else `a spec task may change only scenarios, driver code and <P>: <paths>`. At least one changed path is in S, else `a spec task must add or change a scenario`. Every entry of the base is still in the head, else `a spec task may not remove pending lines: <lines>`. Every entry added to the head names this task, else `a spec task may add pending lines only for itself: <lines>`. Passed with `spec task, <n> pending scenarios added` |
| `feature` | No changed path is in S or D, else `a feature task may not change scenarios or driver code: <paths>`. The head holds the base entries minus every base entry whose task is in the `DependsOn` of the task, else `a feature task must remove exactly the pending lines of its spec dependencies` followed by `(missing removal: <lines>)` for a line of a dependency that is still there and `(unexpected change: <lines>)` for any other added or removed line. Passed with `feature task, <n> pending scenarios released` |
| `fix` | No changed path is in D, else `a fix task may not change driver code: <paths>`. Every change that touches S is a new file or a modified file with no removed line, else `a fix task may only add scenarios: <paths>`. The head entries equal the base entries, else `a fix task may not change <P>`. Passed with `fix task, scenarios only added` |
| `chore` | No changed path is in S, D or P, else `a chore may not change scenarios, driver code or <P>: <paths>`. Passed with `chore, no scenario changed` |

A failed gate has the text of the broken rule as its summary and as its details, so a fix run reads the rule itself. A list
shows at most 5 items and then `and <n> more`, see `ItemList` under Integrity rules. A modified binary file in S, a deleted file and a
renamed file are not added scenarios, so a fix may not do any of them.

The gate parses the base file first. A parse error there throws `InvalidInputException` to the caller and is never a
`Failed` result, because the base file belongs to the owner's branch and no fix round can repair it.

`IWorkspaceGit.ReadFile` gives one case of `FileAtCommit` for each commit, see
[Git delivery](git-delivery.md#change-sets).

| Case | At the base | At the head |
|---|---|---|
| `Text` | parsed with `Parse` | parsed with `TryParse` |
| `Missing` | an empty set | an empty set, so a deleted pending file is fine |
| `NotRegular` | an empty set | the gate fails with `the pending scenarios file is invalid: <P> is not a regular file at the head commit` |
| `Binary` | `VerifyingStage` throws `InvalidInputException` `File '<P>' at commit '<base>' is binary.` before it runs the checks, which ends the attempt as a parse error at the base does | the gate fails with the same text as `NotRegular` |

A link would let a task move its pending lines into another file and keep the driver skipping them. A folder at P, or a
file or a link where a folder of P should be, leaves no pending file to read. At the head the gate fails both, whatever
the change set holds. This rule applies to every task kind and comes before the table.

The head file is agent written, so a head file that does not parse is no usable output and not an exception. `TryParse`
returns its problem, and the gate fails with `the pending scenarios file is invalid: ` and that problem.

### Pending scenarios file

The file lives at `pendingFile` in the target repository, outside the scenario files and the driver, so a feature can
delete lines from it without touching a scenario.

```
# Scenarios waiting for their implementation. One line each: <spec task id> <scenario name>.
add-document-approval Alice_adds_a_document_and_Bob_approves_it
add-document-approval Bob_rejects_a_document_without_a_comment
```

`PendingScenarios.Parse(text, source)` in `src/Cade.Application/Verification/Ladder/PendingScenarios.cs` returns a list of
`PendingScenario` entries with a `TaskId` and a scenario name. A `null` text is a missing file and has no entries.
`PendingScenarios.TryParse(text, source, out scenarios, out problem)` applies the same rules and returns `false` with the
message as `problem` instead of throwing it.

| Rule | Detail |
|---|---|
| Ignored lines | A line that is empty after trimming, or that starts with `#` in its first column |
| Other lines | Exactly a task id, one space and a scenario name, with nothing before or after. A trailing carriage return is dropped |
| Task id | Lowercase words joined by `-`, the same rule as `TaskId` |
| Scenario name | 1 to 200 characters, `PendingScenarios.MaxScenarioLength`, from ASCII letters, digits, `_` and `.` |
| Unique scenario | A scenario name appears once in the file, whichever task it names |

A broken line gives `<source> line <n> is invalid, <rule>.`, which `Parse` throws as `InvalidInputException` for the base
file and `TryParse` returns as its problem for the head file. The number starts at 1 and counts comment lines. The message
never repeats the line, because an agent wrote it. A repeated name gives `<source> lists scenario '<name>' twice.` in the
same way.

### What a project's scenario driver must do

CADE only checks how a task edits the pending file. The project's own scenario driver gives the file its meaning, so it
must do three things before a project configures `specification` in `verifiers.json`.

1. Skip every scenario that the pending file lists, so that the project's own test run stays green on `main` while a spec
   waits for its feature. CADE needs no project specific filter syntax, because the skip lives in the project's test run.
2. Fail when a line of the pending file names no scenario. A wrong name then fails the verification of the spec's own pull
   request and never hides a scenario that was meant to wait.
3. Keep the driver code and the scenario files under the `driver` and `scenarios` patterns, and the pending file under
   neither.

A feature task removes the lines of its spec, so its verification runs those scenarios and the feature is judged by them.

Claushh has no scenario driver yet, so `harness/projects/claushh/verifiers.json` has no `specification` and the gate is
skipped for it with `not configured for this project`.

### How the stages drive the ladder

One attempt runs the stages below. Every rung is evaluated every time, in ladder order, and the fix brief names every
failed rung. A rung with the status `Recorded` or `Skipped` never starts a fix round.

```mermaid
flowchart TD
    I[implement run commits] --> V[VerifyingStage]
    V --> C[Compare base commit and head commit]
    C --> VR[Verifier run, checks in containers]
    VR --> L[VerificationLadder.Evaluate]
    L --> RD[Redact the report]
    RD --> S[SaveVerificationAsync on the head run]
    S --> P{FixPolicy.AfterVerification}
    P -->|passed| RV[ReviewingStage]
    P -->|failed, rounds left| F[FixingStage]
    P -->|failed, no rounds left| H[needs_human with a failure report]
    P -->|size rung failed again after the size round| H
    RV --> RR[Review run, verdict]
    RR --> SV[SaveVerdictAsync on the review run]
    SV --> Q{FixPolicy.AfterReview}
    Q -->|approve| G[gated, the policy gate, then delivering]
    Q -->|request changes, fewer than 2 rounds| F
    Q -->|request changes, 2 rounds used| H
    RR -. no verdict .-> H
    F --> FR[Fix run commits on top of the head]
    FR --> V
```

| Part | Rule |
|---|---|
| Evidence | The `ChangeSet` is `IWorkspaceGit.Compare(head workspace, Attempt.BaseCommit, head commit)`. On a continuation `Attempt.BaseCommit` is the merge base of the branch and the base branch, and `OwnChanges` is the comparison from `Attempt.StartCommit`. Otherwise `OwnChanges` is the `ChangeSet` itself. The stage first checks with `IWorkspaceGit.IsAncestor` that the head holds the last pushed commit, see [Task pipeline](task-pipeline.md#continuing-a-pull-request). The pending scenarios file is read with `IWorkspaceGit.ReadFile` at both commits when `verifiers.json` has a `specification`. The checks are the `CheckResult` list of the verifier run |
| Redaction | `VerifyingStage` redacts the report with `VerificationReport.Redacted` right after the ladder returns it, before anything uses it. The summary, the details and every fired entry go through `SecretSet.Redact`, which replaces the known secret values and the token patterns of `SecretPatterns` with `***`, see [Run records](run-records.md#redaction). The names, statuses and the verifier run id stay. When the secrets cannot be loaded, `SecretRedaction.For` replaces each of those texts with `reason redacted because the secrets could not be loaded`, which is one line without `|` |
| Where the report goes | `IRunEvidenceStore.SaveVerificationAsync` writes the redacted report it into `runs.result` of the head run, the implement run or the last fix run, under `verification`. The verifier run has no row of its own |
| Where the verdict goes | `IRunEvidenceStore.SaveVerdictAsync` writes it into `runs.result` of the review run, with the commit and the database time |
| Rounds | `FixPolicy.MaxRounds` is 2 for the whole attempt. A failed rung and a request for changes draw from the same two rounds |
| Size limit | A failed `Size limit` rung gets one fix round that asks for a smaller change. When the change is over the limit again, the task goes to `needs_human` with a suggestion to split it, and for an issue task CADE files a [proposed epic](intake.md#the-proposed-epic). This happens even with a round left |
| No verdict | A review run with no valid verdict is a reviewer failure. The task goes to `needs_human` with `review <n> failed (...)` and no fix round is spent |
| Pending file at the base | An unparseable pending file at the base commit makes `SpecificationGateRung` throw, and a binary one makes `VerifyingStage` throw before the checks run. The stage lets the exception end the attempt in `needs_human` without a fix round |
| Fix brief | `FixBriefs.For` lists every failed rung, led by the first, or the reasons of the reviewer, see [Task pipeline](task-pipeline.md#fix-policy) |
| Delivery | The push carries the commit of the head run. The body shows one row for each rung, the review, the fix rounds and the policy gate, see [Run records](run-records.md#pull-request-body). The gate reads the same `Changes`, `Verification` and `Verdict`, see [Trust ladder](trust-ladder.md) |

### The diff the reviewer gets

`ReviewDiff.Prepare(changes, leftOut, rules, locks)` in `src/Cade.Application/Verification/Diff/ReviewDiff.cs` turns the
`ChangeSet` of a change, see [Git delivery](git-delivery.md#change-sets), into the text that the reviewer reads. `leftOut`
is `sizeLimit.ignored`, `rules` is the `review` object of `verifiers.json` and `locks` holds one `PackageLockSummary` for
each lock file, `Compared` with its changes or `Unreadable` with the problem. The prompt travels as one argument of
`claude -p` and Linux refuses a single argument over 128 KiB, so the text has a byte cap, `ReviewDiff.MaxBytes` of
60 000. `ReviewDiff` is pure. `ReviewingStage` reads the lock files and hands the summaries in.

The layout of this text is a contract of the review prompt. It changed when the `review` object was added. A lock file
that `packageLocks` covers no longer appears on the `Left out` line, a migration that `shownInFull` covers is shown, and
the package lock blocks come before every patch. A diff that has to be cut is no longer sent to the reviewer, see below.
A project with no `review` object gets the layout it had before.

1. The files are taken in ordinal path order.
2. Each file gets the first treatment that fits. A file is covered by a list of patterns when its path matches one and,
   for a renamed file, its old path matches one too.

| Order | The file is | Treatment |
|---|---|---|
| 1 | covered by `sizeLimit.ignored` and by `shownInFull` and not covered by `notShown` | Its patch is shown in full, as for any other file |
| 2 | covered by `packageLocks` | A package lock block, see below |
| 3 | covered by `sizeLimit.ignored` | Named on the `Left out` line |
| 4 | any other file | Its patch is shown |

3. When at least one file is left out, the first line is `Left out of this diff, generated or lock files: ` followed by their
   paths joined with `, `. The package lock blocks follow in path order, and then the patches in path order, line by
   line.
4. `Text.WholeLines` keeps whole lines while the UTF-8 size of the kept text, with one byte for each line break, stays
   within `MaxBytes`. At the first line that does not fit, it adds the last line `[diff truncated]` and stops, so a line is
   never cut in the middle. The result has no final line break. A text of exactly `MaxBytes` is not cut.

`ReviewDiff.Prepare` returns a `ReviewDiffText` with the text and a `Cut` flag that is true when a line had to be
dropped. The review fails closed. A cut diff means the reviewer would judge code
that it never saw, and that verdict would feed the recorded proposal. When `Cut` is true, `ReviewingStage` starts no review
run, does not count a review and ends the attempt in `needs_human` with
`the review diff is over 60000 bytes, CADE did not ask the reviewer`. The number is `ReviewDiff.MaxBytes`. The cut also
covers a long `Left out` line and a second lock file behind the capped lines of the first, because any cut sets the flag.

A package lock block starts with the line `Package lock <path>:`. One line follows for each package that differs between
the lock file at the base commit and at the head commit. The `changed source of` lines come first, sorted by package
name. The other lines follow, sorted by package name.

| Line | Meaning |
|---|---|
| `added <name> <version>` | The package is in the head lock file only |
| `removed <name> <version>` | The package is in the base lock file only |
| `changed <name> <old> to <new>` | The version differs |
| `changed source of <name> <version>` | The version is the same and `resolved` or `integrity` differs, a typical sign of a swapped package |

The `changed source of` lines are never cut by the 200 line cap and do not count toward it, because a swapped source is the change that
matters most. At most `ReviewDiff.MaxLockLines`, 200, of the other lines are shown, and the line `and <n> more` follows
when there are more.
A package without a `version`, such as a linked workspace, is shown as `unversioned`. A lock file with no difference has
the header line only. A lock file that could not be read gets the single line
`Package lock <path>: could not be read, <reason>`, and so does a covered lock file that has no summary.

`ReviewingStage` reads the lock file text with `IWorkspaceGit.ReadFile` at `Attempt.BaseCommit`, under the old path of a
renamed file, and at the head commit. `Text` gives its content. `Missing` and `NotRegular` give `null`, which the reader
treats as a lock file with no packages. It passes both texts to `IPackageLockReader.Compare`. The only implementation is
`NpmPackageLockReader` in `src/Cade.Adapters.Local/PackageLocks/`.

| Rule of `NpmPackageLockReader` | Detail |
|---|---|
| Format | `lockfileVersion` 2 or 3. The packages come from the `packages` object |
| Which entries | The keys that start with `node_modules/` and the keys that hold `/node_modules/`, such as the dependency of a workspace folder. Each entry is compared under its full lock key, so two keys never hide each other. The name shown is the rest of a key that starts with `node_modules/` and the whole key otherwise, such as `@scope/pkg`, `a/node_modules/dep` and `packages/web/node_modules/dep`. When two keys of the base and head lock files together give the same name, for example `node_modules/a/node_modules/dep` and `a/node_modules/dep`, the summary shows the full keys of those entries. The root key `""` and the other keys, such as a workspace folder itself, are skipped |
| Compared per entry | `version`, then `resolved` and `integrity` |
| Bounds | At most 16 000 000 characters of text, a JSON depth of 64, and 300 characters for a name or a version |
| Refused text | The text is not JSON, is not an object, has no `lockfileVersion` of 2 or 3 or no `packages` object, has an entry or a `version`, `resolved` or `integrity` of the wrong type, or has a name or a version that is empty or holds a space, a control character or an invalid character |

A refused text is no usable output, so the reader returns `PackageLockSummary.Unreadable` with a one-line reason and throws
nothing. A binary lock file reads as `Binary`, which `ReviewingStage` turns into `Unreadable` with
`File '<path>' at commit '<sha>' is binary.` on one line, the base side first. Either case becomes the `could not be read`
line and the review goes on. The
lock file text is agent written and reaches the reviewer model only, so the refusals keep a forged name or version
from adding lines to the summary. A missing commit or a head run
without a workspace is not a fault of the text and ends the attempt in `needs_human` like any other orchestrator error.

`Text.WholeLines` is internal to `Cade.Application`.

## Failure modes

| Failure | Result |
|---|---|
| `verifiers.json` does not exist | `Harness file '<path>' does not exist.` |
| Either file breaks a rule above | `Harness file '<path>' is invalid, <rule>.` |

Both are `InvalidInputException`. `cade enqueue` prints the message and exits with 3. A run that is prepared by the
worker fails before the run id exists. For the implement run the pipeline queues the task again. A preparation error of a
fix run or a review run ends in `needs_human`, see `FixingStage` and `ReviewingStage` in
[Task pipeline](task-pipeline.md#verifying-reviewing-and-fixing). A harness error in `VerifyingStage` also ends in `needs_human`,
because the agent has started by then, see [Task pipeline](task-pipeline.md#stages). See also
[Troubleshooting](../operations/troubleshooting.md#a-command-exits-with-3-before-anything-runs).

| Failure of a stage | Result |
|---|---|
| A verifier run throws, for example a check container cannot start | the attempt ends in `needs_human` with `orchestrator error: <message>`, and no fix round is spent |
| The secrets cannot be loaded when the report is redacted | every summary, detail and fired entry of the stored report is `reason redacted because the secrets could not be loaded`, so the fix prompt, the task reason and the pull request notes carry no check output |
| The change fails a rung twice after two fix rounds | `needs_human` with `verification failed after 2 fix rounds: <rung>: <summary>` |
| The change is over the size limit after the size round | `needs_human` with `change is over the size limit after a fix round, split the task: <summary>`, and a [proposed epic](intake.md#the-proposed-epic) for an issue task |
| The reviewer asks for changes after two fix rounds | `needs_human` with `reviewer requested changes after 2 fix rounds: <first reason>` |
| The reviewer returns no verdict | `needs_human` with `review <n> failed (...)` |
| The review diff has to be cut at `ReviewDiff.MaxBytes` | `needs_human` with `the review diff is over 60000 bytes, CADE did not ask the reviewer`. No review run starts and no fix round is spent |
| A lock file in `packageLocks` is binary or not a readable npm lock file | The diff holds `Package lock <path>: could not be read, <reason>` and the review runs. The stage does not fail |

| Failure of a verifier run | Result |
|---|---|
| The checkout, the sidecars or the start of a check container fail | `VerifierRunner.RunAsync` throws the exception after it has removed the containers, the run network and the checkout. No later check runs |
| The checkout cannot be deleted | A warning is logged. The folder stays until the next startup sweep archives it, see [Worker](worker.md#startup-sweep) |

## Tests

| Class | Covers |
|---|---|
| `PathGlobTests` | The matching rules and the rejected patterns |
| `ReviewDiffTests` | The patches in path order, the left out files that are named and not shown, a renamed file that is left out only when both its paths match, a migration that is shown in full while its generated companions stay out, the package lock blocks before the patches, with source changes first and outside the 200 line cap, its header-only block, its `could not be read` line, a `Compared` and an `Unreadable` summary side by side and the `Cut` flag at, below and above the byte limit, the lock files that `PackageLocksOf` selects, empty rules that keep the old output, and the cut at the byte limit with multi-byte lines |
| `NpmPackageLockReaderTests` | Added, removed, version changed and source changed packages, nested and scoped names, a decoy key that cannot hide a swapped source, the skipped root and workspace folder keys, a workspace dependency, a missing side, lockfile version 2, and every refused text as `PackageLockSummary.Unreadable` with its one-line reason and no exception, the problem of the before side first |
| `ProjectFilesTests` | Reading both files, and every rule above through `GitHarness`, including an unknown key and a `null` entry in lists of both files, and the optional `review` object with its lists, its invalid patterns and its `null` entries |
| `SharedValuesTests` | The Claushh files are valid, with its three `review` lists, its sidecar uses the shared Postgres image and a sidecar variable cannot take the name of an environment variable that `ClaudeCodeCli` sets, the token excluded |
| `CadeCheckTests` | `cade-check` in a real container, see [Harness](harness.md#cade-check) |
| `VerifierRunnerTests` | The container of each check, its name, network, role, command and workspace, the environment of a verifier container, a sidecar variable that takes the name `CADE_PROJECT`, the status, exit code and output of each result, the cut of a long output to whole lines within 64 KiB, the cleanup after a failed start and the run directory. They use `ScriptedSandboxRuntime` and need no Docker |
| `VerifierRunnerDockerTests` | A check that sees the committed file and not the uncommitted one, no container or network left behind, and a check that reaches the sidecar. They carry the Docker trait |
| `ChecksRungTests`, `IntegrityRungTests`, `SizeLimitRungTests` and `ArchitectureRungTests` | The results of each rung, every integrity rule, the limits with ignored, binary and renamed files, a migration that the reviewer sees in full and that still does not count, the skipped architecture rung, and the size and integrity of a continuation that count only the agent's own changes. They build `LadderEvidence` through `LadderSamples` and need no Docker |
| `PendingScenariosTests` | The lines that are read, the ignored lines, a missing file, each malformed line with its line number, the 200 character limit and a repeated scenario, all through `Parse`, which throws the problem of `TryParse` as `InvalidInputException` |
| `SpecificationGateRungTests` | The skipped gate, a broken base file that throws, an invalid pending file and a repeated scenario at the head, which `TryParse` refuses so the gate fails without an exception, a pending file or a folder of it replaced by a link, then every rule of each task kind, among them a feature that changes a scenario, keeps a line of its spec or removes a line of another task, a spec that adds a line for another task, and a fix that edits an existing scenario line. They need no Docker |
| `FixPolicyTests`, `FixBriefsTests` and `LadderNotesTests` | The rows of the fix policy, the brief of a report and of a verdict with its cut at 24 KiB, the two largest prompts below the argument limit, and the notes of the pull request body |
| `TaskPipelineTests` | The stages end to end on `ScriptedSandboxRuntime`, from a passing ladder to a third failure, a size failure, recorded integrity rules, a missing verdict and a verifier infrastructure error, see [Task pipeline](task-pipeline.md#tests) |
| `VerificationLadderTests` | The registration order, that every rung runs after a failure, the failures of a report, and the rungs that `AddCadeApplication` registers |
| `VerificationReportTests` | `Redacted` rewrites the summary, the details and each fired entry, keeps a `null` detail and keeps names and statuses |
| `ItemListTests` | The cut at 5 items with the count of the rest, and the replaced characters |
| `TextTests` | The cut marker of `Text.Shorten` naming its budget, a surrogate pair kept whole by `Shorten` and `FirstLine`, and every control character that `OneLine` turns into a space |
| `RunIdTests` and `SandboxNameTests` | `Verifier_run_id_carries_its_sequence` and `Check_name_extends_the_run_name` |
| `RunPreparationTests` | An invalid `verifiers.json` fails before the run exists, so does a broken template, and a fix failure that holds a secret value or a token reaches the prompt as `***` |
| `QueueCommandLineTests` | `cade enqueue` with an invalid `verifiers.json` exits with 3 |

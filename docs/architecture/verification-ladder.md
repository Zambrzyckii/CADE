# Verification ladder

## Purpose

The verification ladder decides whether a committed change may reach delivery. It is a list of rungs, and this is the
order in which they are meant to run once all of them exist.

1. The project verifiers, which are the commands of the target project, such as its build and its tests.
2. The integrity checks, which look at how the change treats tests and configuration.
3. The pull request size limit.
4. The specification gate.
5. The architecture rung.
6. A reviewer session with fresh context.

The order goes from the checks a machine decides to the check that costs a model session, and the checks that cost the
least come before the checks that cost the most. A change that fails a cheap rung never pays for a later one.

The rungs are built one at a time. At this commit the page covers the files that configure them, which are read before a
run starts, and the verifier run, which executes the checks of the first and the fifth rung in containers. Nothing
evaluates a rung over that evidence yet.

## How it works

### Project files

Each target project has two files in its harness folder, see [Harness](harness.md). The folder name is the repository
name in lower case.

| File | Content | When it is missing |
|---|---|---|
| `harness/projects/<project>/verifiers.json` | The checks, the test file patterns, the size limit, the integrity markers and the optional specification rules | An error, because every project needs checks |
| `harness/projects/<project>/sidecars.json` | The services that the checks need, such as a database | No sidecars |

`IHarness.ReadVerification` returns a `ProjectVerification` and `IHarness.ReadSidecars` returns a list of
`SidecarDefinition`. `GitHarness` in `src/Cade.Adapters.Local/Harness/` implements both. It finds the paths through
`HarnessLayout` and gives the text to `ProjectFiles`, which deserializes it, validates it and maps it to the records.
JSON is parsed only in that adapter, and the records live in `Cade.Application/Verification/`.

Two callers read the files. `EnqueueCommand` reads them after the project instructions, so a broken file is reported by
`cade enqueue` with exit 3 and no task is inserted. `RunPreparation` reads them in the same order and puts them into the
`PreparedRun` as `Verification` and `Sidecars`, so a broken file fails before the run exists.

The internal document classes of `VerificationDocument.cs` and `SidecarsDocument.cs` are read with camel case names.
An unknown key, a key of the wrong type, a `null` where a value is required and a missing required key are
`JsonException`s. A `null` inside a list or as a value of `environment` is not, so `ProjectFiles` rejects it before it
uses the list. It turns every error into an `InvalidInputException` with the message
`Harness file '<path>' is invalid, <rule>.`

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

`ProjectVerification.Architecture` is empty and `Specification` is `null` when the file leaves them out.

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
| A list holds `null` | `<list> must not hold null`, where `<list>` is the key such as `verifiers`, `testFiles` or `skipMarkers` |

The check name follows the rule of `TaskId`, with the extra limit of 40 characters.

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
| `sidecars`, or `ready`, `tmpfs` or `environment` of a sidecar, holds `null` | `sidecars must not hold null` or `sidecar '<n>' <key> must not hold null` |

The reserved names are kept in three lists in `ProjectFiles`, the prefixes, the suffixes and the exact names. They keep
a sidecar variable from taking a name that CADE, Claude Code or the proxy settings use. The exact names are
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

`VerifierRunner` in `src/Cade.Application/Verification/` runs the checks of a project against one commit. A caller gives it
a `VerifierRunRequest` with the task, the head `Workspace` of the attempt, the commit, the `ProjectVerification`, the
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
    loop every verifier, then every architecture check
        V->>S: RunAsync(cade-check name)
        S-->>V: stdout lines, exit
    end
    V->>E: DisposeAsync
    V->>W: Discard(checkout)
```

| Part | Rule |
|---|---|
| Run id | `RunId.ForVerifier(task id, now, sequence)`, which is `<task id>-<UTC yyyyMMddHHmmss>-verify-<sequence>`. A sequence below 1 throws `ArgumentOutOfRangeException`. The run has no row in `runs` and no `record.json` |
| Checkout | `IWorkspaceStore.CheckOutAsync` clones the commit from the orchestrator git directory of the head workspace, see [Git delivery](git-delivery.md). The agent's own folder is never read, so a file that the agent left uncommitted is not there |
| Environment | `RunEnvironment.OpenAsync` creates the run network and starts the sidecars. One environment serves every check of the run |
| Containers | One container per check, named `cade-run-<run id>-check-<name>` (`SandboxName.ForCheck`), with the role `Verifier`, the checkout at `/workspace`, the harness at `/harness`, the limits of `Cade:Sandbox` and the run network. The command is `/harness/bin/cade-check <name>` and there is no handoff |
| Environment variables | The variables of the sidecars, such as `CLAUSHH_TEST_DATABASE`, and `CADE_PROJECT`. The `SecretSet` is empty, so a verifier container holds no token |
| Order | Every check of `verifiers`, then every check of `architecture`. A failed check does not stop the next one |
| Timeout | `timeoutSeconds` of the check plus `VerifierRunner.ContainerGrace` of 60 s. `cade-check` stops the check first, so the container timeout is only the last resort |
| Status | Exit code 0 is `Passed`, a stopped container is `TimedOut` and any other exit is `Failed` |
| Output | Every stdout and stderr line goes to the run output, see [Run records](run-records.md#files-of-a-run). `CheckResult.Output` holds the stdout lines of the check joined with a line feed, and its last 64 KiB when it is longer |
| Cleanup | The environment is disposed and the checkout is discarded also when a check throws. A failed discard is logged as a warning and not thrown |

`CheckResult` also carries the `CheckRung`, `Verifiers` or `Architecture`, and the exit code, which is `null` for a
container that was stopped.

### The diff the reviewer gets

`ReviewDiff.Build(changes, leftOut)` in `src/Cade.Application/Verification/ReviewDiff.cs` turns the `ChangeSet` of a
change, see [Git delivery](git-delivery.md#change-sets), into the text that the reviewer reads. The prompt travels as one
argument of `claude -p` and Linux refuses a single argument over 128 KiB, so the text has a byte cap, `ReviewDiff.MaxBytes`
of 60 000.

1. The files are taken in ordinal path order.
2. The files whose path matches one of the `leftOut` patterns are not shown. When there is at least one, the first line is
   `Left out of this diff, generated or lock files: ` followed by their paths joined with `, `.
3. The `Patch` of every other file follows, line by line.
4. `WholeLines.Within` keeps whole lines while the UTF-8 size of the kept text, with one byte for each line break, stays
   within `MaxBytes`. At the first line that does not fit, it adds the last line `[diff truncated]` and stops, so a line is
   never cut in the middle. The result has no final line break.

`WholeLines` is internal to `Cade.Application`.

## Failure modes

| Failure | Result |
|---|---|
| `verifiers.json` does not exist | `Harness file '<path>' does not exist.` |
| Either file breaks a rule above | `Harness file '<path>' is invalid, <rule>.` |

Both are `InvalidInputException`. `cade enqueue` prints the message and exits with 3. A run that is prepared by the
worker fails before the run id exists, and the pipeline queues the task again as for any preparation error, see
[Task pipeline](task-pipeline.md#steps). See also
[Troubleshooting](../operations/troubleshooting.md#a-command-exits-with-3-before-anything-runs).

| Failure of a verifier run | Result |
|---|---|
| The checkout, the sidecars or the start of a check container fail | `VerifierRunner.RunAsync` throws the exception after it has removed the containers, the run network and the checkout. No later check runs |
| The checkout cannot be deleted | A warning is logged. The folder stays until the next startup sweep archives it, see [Worker](worker.md#startup-sweep) |

## Tests

| Class | Covers |
|---|---|
| `PathGlobTests` | The matching rules and the rejected patterns |
| `ReviewDiffTests` | The patches in path order, the left out files that are named and not shown, and the cut at the byte limit with multi-byte lines |
| `ProjectFilesTests` | Reading both files, and every rule above through `GitHarness`, including an unknown key and a `null` entry in lists of both files |
| `SharedValuesTests` | The Claushh files are valid, its sidecar uses the shared Postgres image and a sidecar variable cannot take the name of an environment variable that `ClaudeCodeCli` sets, the token excluded |
| `CadeCheckTests` | `cade-check` in a real container, see [Harness](harness.md#cade-check) |
| `VerifierRunnerTests` | The container of each check, its name, network, role, command and workspace, the environment of a verifier container, the status, exit code and output of each result, the cut of a long output to whole lines within 64 KiB, the cleanup after a failed start and the run directory. They use `ScriptedSandboxRuntime` and need no Docker |
| `VerifierRunnerDockerTests` | A check that sees the committed file and not the uncommitted one, no container or network left behind, and a check that reaches the sidecar. They carry the Docker trait |
| `RunIdTests` and `SandboxNameTests` | `Verifier_run_id_carries_its_sequence` and `Check_name_extends_the_run_name` |
| `RunPreparationTests` | An invalid `verifiers.json` fails before the run exists, and so does a broken template |
| `QueueCommandLineTests` | `cade enqueue` with an invalid `verifiers.json` exits with 3 |

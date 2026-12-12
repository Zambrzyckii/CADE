# Run records

## Purpose

This page describes what the worker stores about one run and how a run is identified. A run record is a JSON file
with the outcome of the run and the versions of everything that took part, so a result can be traced back to the
task, the image, the model and the harness. The code is in `src/Cade.Domain/`, `src/Cade.Worker/Runs/`, `src/Cade.Worker/CommandLine/`,
`src/Cade.Application/Ports/IHarness.cs` and `src/Cade.Adapters.Local/Harness/GitHarness.cs`.

## How it works

### Run id

`RunId.For(task, startedAt)` in `src/Cade.Domain/Runs/RunId.cs` returns `<taskId>-<UTC yyyyMMddHHmmss>`, for example
`t1-20261210080910`. The time is converted to UTC and formatted with `CultureInfo.InvariantCulture`. `RunOnce` passes
the time of its `TimeProvider`. The run id names the workspace directory (`StorageLayout.WorkspaceFor`) and the container,
`cade-run-<runId>` (`SandboxName.For`).

### Task file

`TaskFile.Read(path)` in `src/Cade.Worker/CommandLine/TaskFile.cs` reads a task and returns a `TaskSpec` with `Id`,
`Title` and `Body`. The file name gives the id, and `TaskSpec.Parse` in `src/Cade.Domain/Tasks/TaskSpec.cs` checks the
text. A broken rule throws `InvalidInputException` with the message `Task file '<path>' is invalid, <rule>.`

| Part | Rule |
|---|---|
| `Id` | The file name without `.md`. `TaskId` allows lowercase letters `a` to `z`, digits and single `-` between words, so `fix-login-page` is valid and `fix_login` or `fix--login` is not |
| `Title` | The first line, written `# <Title>`. `TaskTitle` requires 3 to 8 words separated by single spaces, an uppercase first letter and no `.` at the end |
| `Body` | The whole file. It must contain a line `## Goal` and a line `## Acceptance criteria` |

`TaskId` tests one character at a time and not with a regular expression that ends in `$`, which also matches before a
trailing newline. A task id with a trailing newline is therefore refused. The id becomes part of the branch name and
the run id, and a line break there would end up in a git refspec and in a path.

### Harness version

`IHarness.ReadVersion()` finds the git repository that contains the harness folder with `Repository.Discover` and
returns a `HarnessVersion`. It holds two `TreeVersion` values, each with a `Sha` and a `WorkingTreeState` of `Clean`
or `Dirty`. `RunOnce` writes them into four fields of the record, and `Dirty` becomes `true`.

| Record field | Value |
|---|---|
| `RepoCommit` | `Repository.Sha`, the sha of `HEAD` |
| `RepoDirty` | `Repository.State`, whether the repository has uncommitted changes. Untracked files count |
| `HarnessTree` | `Harness.Sha`, the sha of the tree of the harness folder at `HEAD`, the same value as `git rev-parse HEAD:harness` |
| `HarnessDirty` | `Harness.State`, whether there are uncommitted changes under the harness folder only |

`ReadVersion` throws `InvalidInputException` when the folder is not inside a repository, when the repository has no
commit, or when the folder is not committed at `HEAD`. The texts are in [Harness](harness.md#version-stamp).

The harness is versioned by this tree hash because it lives in the same repository as the worker.
A commit outside `harness/` leaves
`HarnessTree` unchanged, so two runs that used the same prompts, settings and image recipe show the same value. The
dirty flags tell whether the committed value is the whole truth. A run made with uncommitted harness changes is
marked, and its tree hash does not describe what actually ran.

### Run record

`RunRecordStore.Write(runDirectory, record)` creates the directory when needed, writes `record.json` in it and
returns the path. `RunRecordStore.Read(path)` reads it back. The JSON uses camelCase names and is indented, and an
enum is written as its name, for example `"outcome": "NoChanges"`.

| Field | Meaning |
|---|---|
| `RunId` | The run id |
| `TaskId` | The id of the task file |
| `Repo` | The target repository as `<owner>/<name>` |
| `BaseBranch` | The branch the workspace was cloned from |
| `BaseCommit` | The commit of that branch the run started from |
| `RepoCommit` | The commit of the CADE repository, from `HarnessVersion` |
| `RepoDirty` | Whether the CADE repository had uncommitted changes |
| `HarnessTree` | The tree hash of `harness/`, from `HarnessVersion` |
| `HarnessDirty` | Whether `harness/` had uncommitted changes |
| `ClaudeVersion` | The Claude Code version |
| `Model` | The model name |
| `ImageId` | The id of the sandbox image |
| `Runtime` | The sandbox runtime that ran the agent |
| `SessionId` | The Claude Code session id, or `null` when no session started |
| `Subtype` | The `subtype` of the result line, or `null` when there was no result |
| `IsError` | The `is_error` of the result line, or `null` |
| `NumTurns` | The number of turns the result line reports, or `null` |
| `TotalCostUsd` | The cost the result line reports, or `null`. It is an estimate |
| `ToolCalls` | The number of tool calls counted in the transcript |
| `ExitCode` | The exit code of the container, or `null` when it was not read, for example after a timeout |
| `StartedAt` | When the run started |
| `Duration` | How long the run took, written as a `TimeSpan` string |
| `Outcome` | One of the outcomes below |
| `PullRequest` | The URL of the pull request, or `null` |
| `Error` | The error message when the outcome is `OrchestratorError`, or `null`. For a kept workspace whose `.git` could not be renamed, it holds that failure, after an earlier message when there is one. `RunOnce` passes the message of an exception through `SecretSet.Redact`, which replaces every loaded secret value with `***`. It replaces longer values first, so a value that contains another is masked whole. It never holds a secret value |

`SessionId`, `Subtype`, `IsError`, `NumTurns` and `TotalCostUsd` have the same meaning as the fields of
`SessionStarted` and `SessionFinished` in [Agent run](agent-run.md).

### Outcomes

| `RunOutcome` | Meaning |
|---|---|
| `PullRequestOpened` | The agent changed files, the changes were committed and pushed, and a pull request was opened or reused |
| `NoChanges` | The agent finished and the workspace equals the base commit, so nothing was committed, pushed or opened |
| `AgentFailed` | The agent run ended in an error |
| `TimedOut` | The agent did not finish within `TimeoutSeconds` and was stopped |
| `OrchestratorError` | The worker itself failed, and the agent did not |

### Files of a run

`RunOnce` ([Overview](overview.md)) creates one directory per run, `<DataRoot>/runs/<runId>/`, before it starts the
agent. `StorageLayout.Runs` is `<DataRoot>/runs`. `RunRecordStore.Write` gets the directory and adds the file name
`RunRecordStore.FileName`. The two other files are written by the run output store, see below.

| File | Written by |
|---|---|
| `record.json` | `RunRecordStore.Write`, at the end of every run that got past the input checks, unless the write itself throws |
| `transcript.jsonl` | `FileRunOutputStore`, one line per stdout line of the sandbox, noise included |
| `stderr.log` | `FileRunOutputStore`, one line per stderr line of the sandbox |

`FileRunOutputStore` in `src/Cade.Adapters.Local/Runs/` implements the port `IRunOutputStore`. `AgentRunner` opens one
`IRunOutput` for the run id and writes every sandbox line to it. The file names are `RunDirectoryLayout.TranscriptFile`
and `RunDirectoryLayout.StderrFile`, and the directory is `RunDirectoryLayout.DirectoryFor(run)`, which is
`<DataRoot>/runs/<runId>/`. `OpenAsync` creates the directory when it is missing and overwrites an existing file. Both
files flush after each line.

A run that fails in the input checks (secrets file, task file, harness files, image id) creates no directory and no
record. In the record, `Runtime` is `docker`, `ClaudeVersion` is the version from the init line or else the tag of
the image, and `Model` is the model from the init line or else the configured one. `Duration` is the time of the
whole run, and `BaseCommit` is empty when the failure came before the workspace existed.

### Pull request body

`PullRequestBody.Build(task, record)` returns the task body, a blank line, a line `---`, a blank line, and a two-column table
with the header `| Field | Value |`.

| Row | Value |
|---|---|
| Run | `RunId` |
| Base commit | `BaseCommit` |
| CADE commit | `RepoCommit`, followed by ` (dirty)` when `RepoDirty` is true |
| Harness tree | `HarnessTree`, followed by ` (dirty)` when `HarnessDirty` is true |
| Claude Code | `ClaudeVersion` |
| Model | `Model` |
| Image | `ImageId` |
| Turns | `NumTurns`, or `not reported` when it is `null` |
| Cost (USD, estimate) | `TotalCostUsd`, or `not reported` when it is `null` |

Numbers are formatted with `CultureInfo.InvariantCulture`, so the cost of `0.12m` is `0.12` on a machine with a
Polish culture too. The method reads only these record fields, so the caller can build the body before the outcome
is known.

### Secret scan

`IWorkspaceGit.FindSecret(workspace, commit, needles)` checks the agent's commit before it is pushed. The Claude
token is readable inside the sandbox, so an agent that was talked into writing it to a file would otherwise get it
pushed to a public repository. `RunOnce` builds the needles with `SecretScanPolicy.NeedlesFor(secrets)`. It gives one
`SecretNeedle` for each loaded secret, in the order of `SecretSet.All`, with the key name as label, and then the text
`sk-ant-` with the label `sk-ant- pattern`.

1. `GitWorkspaceGit` opens the workspace with `VerifiedWorkspaceRepository.Open` and hands it to `CommitSecretScanner`.
2. It compares the tree of `workspace.BaseCommit` with the tree of the commit and takes every added, modified or
   renamed file. Binary files are included.
3. For each of them it searches the UTF-8 bytes of the path, and of the old path of a rename, for the UTF-8 bytes of
   each needle in order. A directory name is part of the path.
4. It reads the full content of each file and runs the same search on its bytes.
5. It returns the first matching `SecretNeedle`, whose label is `CLAUDE_CODE_OAUTH_TOKEN`, `CADE_GITHUB_TOKEN` or
   `sk-ant- pattern`, and returns `null` when nothing matches. `RunOnce` writes only the label, as
   `secret found in commit: <label>`. The `ToString()` of a `SecretNeedle` returns the label.

The scan looks for the exact bytes of the values. It does not see a value that the agent encoded, split or
transformed, so it is a last check and not a replacement for keeping the tokens out of reach.

## Failure modes

| Situation | Result |
|---|---|
| A task file breaks a rule | `TaskFile.Read` throws `InvalidInputException` naming the path and the rule |
| The harness folder is outside a repository, the repository has no commit, or the folder is not committed | `IHarness.ReadVersion` throws `InvalidInputException` |
| `record.json` is empty or not valid JSON | `RunRecordStore.Read` throws `JsonException` |
| `record.json` holds the JSON value `null` | `RunRecordStore.Read` throws `InvalidOperationException` naming the path |
| The workspace's `.git` fails the checks of `VerifiedWorkspaceRepository.Open` | `FindSecret` throws `UntrustedWorkspaceException` before it reads any file |
| The commit or the base commit is not in the workspace | `FindSecret` throws `InvalidOperationException` |

## Tests

None of these tests needs Docker or the network. The tests of the secret types, the secrets file and the paths are listed in
[Configuration](../operations/configuration.md) and [Testing](testing.md).

| Test | What it proves |
|---|---|
| `Valid_file_loads_id_title_and_body` | the id comes from the file name and the title from the first line |
| `Invalid_titles_are_rejected` | a one word title, a lowercase start, a trailing period and nine words are refused |
| `Invalid_file_name_is_rejected` | `Bad_Name.md` is refused |
| `Invalid_ids_are_rejected` | an empty id, uppercase, `_`, a leading or trailing `-`, `--`, a space and non-ASCII letters are refused |
| `Trailing_newline_is_rejected` | the id `fix-login\n` is refused |
| `Invalid_titles_report_the_rule` | `TaskTitle.TryParse` returns the text of the broken rule |
| `Missing_heading_is_named` | a task without `## Goal` or without `## Acceptance criteria` is refused with the heading in the message |
| `Message_starts_with_the_source` | the message of `TaskSpec.Parse` begins with the source it was given |
| `Harness_tree_matches_the_folder_tree_at_HEAD` | `Harness.Sha` equals `git rev-parse HEAD:harness`, `Repository.Sha` equals `HEAD` and both states are `Clean` |
| `Harness_tree_is_unchanged_by_commits_outside_the_harness` | a commit outside `harness/` changes `Repository.Sha` and not `Harness.Sha` |
| `Dirty_flags_follow_uncommitted_changes` | an untracked file outside the harness makes only `Repository.State` `Dirty`, a change inside makes both `Dirty` |
| `Run_id_is_task_id_and_utc_timestamp` | the time `2026-12-10T10:09:10+02:00` gives `t1-20261210080910`, so the time is converted to UTC |
| `Record_round_trips` | a record written and read back is equal, and it is stored as `record.json` |
| `Outcome_is_written_as_a_string` | `record.json` contains `"outcome": "NoChanges"` |
| `Body_has_task_text_and_run_table` | the body starts with the task and has the table rows, with the cost as `0.12` under the `pl-PL` culture |
| `Missing_cost_shows_not_reported` | a `null` cost shows `not reported` |
| `Token_value_in_a_new_file_is_found` | a new file with the Claude token gives `CLAUDE_CODE_OAUTH_TOKEN` |
| `Token_value_in_a_file_name_is_found` | a new file whose name holds the GitHub token gives `CADE_GITHUB_TOKEN` |
| `Token_value_in_a_directory_name_is_found` | a new file in a directory named like the Claude token gives `CLAUDE_CODE_OAUTH_TOKEN` |
| `Sk_ant_pattern_in_a_modified_file_is_found` | a tracked file that gains `sk-ant-abc` gives `sk-ant- pattern` |
| `Clean_commit_returns_null` | a commit without a secret gives `null` |
| `FindSecret_finds_a_token_in_the_old_path_of_a_renamed_file` | with `diff.renames` set to true, a file renamed away from a path that holds the Claude token gives `CLAUDE_CODE_OAUTH_TOKEN` |

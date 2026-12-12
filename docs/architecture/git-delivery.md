# Git delivery

## Purpose

This page describes the host-side git pieces of a run. A bare mirror keeps a local copy of the target repository,
and a fresh workspace is cloned from it for each run. The sandbox mounts that workspace and the agent edits files
in it. After the sandbox is gone, the orchestrator turns the workspace into one commit, pushes the agent branch and
opens or reuses a pull request. The mirror, the clone and the retention of a kept workspace are in
`src/Cade.Adapters.Local/Workspaces/` behind the port `IWorkspaceStore`. The verified opening of a workspace, the
commit, the secret scan and the push are in `src/Cade.Adapters.Local/WorkspaceGit/` behind the port `IWorkspaceGit`.
The clone URL, the push target and the pull request are in `src/Cade.Adapters.GitHub/` behind the port
`IRepositoryHost`.

## How it works

```mermaid
flowchart LR
    G[Target repository] -->|fetch| M[Bare mirror]
    M -->|file:// clone| W[Workspace]
    W -->|mounted at /workspace| S[Sandbox]
    W -->|verified open| O[GitWorkspaceGit]
    O -->|CommitChanges| C[One commit]
    C -->|fetch| T[Temporary bare repository]
    T -->|force push| R[Remote agent branch]
    R -->|find or create| P[Pull request]
```

### Mirror

The sandbox never reaches GitHub, so the worker first keeps a local copy of the repository and
clones every workspace from it. `RepositoryMirror.EnsureUpToDate(cloneUrl, repository, ct)` does this and returns the
path of the mirror, `<DataRoot>/mirrors/<owner>/<name>.git`. `StorageLayout.MirrorFor(repository)` builds that path.

- When the mirror does not exist, it is created with `Repository.Init(path, isBare: true)` and gets the remote
  `origin` with `cloneUrl`.
- Every call then fetches `origin` with `Prune` set, so a branch deleted upstream disappears from the mirror. The fetch
  stops when the token is cancelled, see [Cancellation](#cancellation).
- The fetch refspec is `+refs/heads/*:refs/heads/*`. Upstream branches land directly in `refs/heads/*` of the
  mirror, and no `refs/remotes/*` namespace exists. A forced update upstream is accepted because of the leading `+`.

The remote is added only when the mirror is created. A later call with another `cloneUrl` for the same
repository still fetches from the URL stored first. The mirror's own `HEAD` is never used, because a workspace
names its base branch explicitly.

### Workspace

`GitWorkspaceStore` implements `IWorkspaceStore`, the port that `Cade.Application` defines for workspaces.
`CreateAsync(request, ct)` takes a `WorkspaceRequest` with the run id, the repository, the clone URL, the base branch
and the `AgentBranch`. It updates the mirror and then calls `WorkspaceCloner.Clone`, which gives each run its own
directory, `<DataRoot>/workspaces/<runId>` (`StorageLayout.WorkspaceFor(run)`). The git work runs on a thread-pool
thread. The method checks its cancellation token before the mirror and before the clone, and both steps stop when it is
cancelled, see [Cancellation](#cancellation). `Clone` throws `InvalidOperationException` when the
directory already exists, so two runs never share a workspace. The result is a `Workspace` record with the
`WorkspaceLocation`, the `AgentBranch` and the `CommitId` of the base commit.

1. The mirror is cloned from `"file://" + mirrorPath` on the base branch. A clone from a plain local path would
   hardlink the mirror's object files, and the sandbox user could then rewrite files that belong to the mirror. The
   `file://` URL makes libgit2 copy the objects instead, so the workspace shares no file with the mirror.
2. The remote `origin` is removed. Its URL is a path on the host, which means nothing inside the sandbox.
3. The base commit is read from `HEAD`, then the branch of the request is created and checked out. The base commit is
   the commit the run started from.

`Discard(workspace)` removes the directory with everything in it, and does nothing when the directory is gone. When it
throws, `RunFinalizer` keeps the outcome, adds `could not delete the workspace: <message>` to the errors and calls
`Retain` on that workspace, so the leftover directory gets the same treatment as any kept workspace.

`Retain(workspace)` is for a workspace that stays on disk. It renames the workspace's `.git` entry to `.git.untrusted`
(`WorkspaceRetention.HiddenGitName`) and returns a `RetainedWorkspace`. `RunFinalizer` calls it for every workspace it
keeps, that is after `TimedOut`, `AgentFailed`, `OrchestratorError`, `SecretDetected` and `Cancelled`, and for a workspace whose delete failed. A kept workspace is meant to be read by the
owner, and a git command there would run the `core.fsmonitor`, `core.pager` or hook the agent wrote into `.git/config`.
The rename removes only that most obvious trigger. The agent can plant a bare repository layout (`HEAD`, `objects/`,
`refs/`, `config`) at the workspace root or in any folder, and host git discovers it and reads its config. The
protection is the rule never to run git or open a git-aware tool anywhere in a kept workspace. The entry is renamed
without following it, so a directory, a gitfile and a symbolic link are moved as they are, a dangling link included.
When the workspace directory no longer exists, `Retain` returns `Hidden` and touches nothing.

The agent runs as the host user, so it can remove access to the workspace root, for example with mode 555 or 000. Before
it looks for `.git`, `Retain` gives the owner read, write and execute permission on the root. An entry the agent left at
`.git.untrusted` is deleted first, without following a link, and when it is a directory the owner gets read, write and
execute permission on it and on every directory inside it before the delete. A rename that still fails does not throw.
`Retain` returns the exception message in `HideFailure`, and `GitMetadata` is `StillPresent` when
`WorkspaceRetention.HasGitEntry` still answers yes or cannot decide, otherwise `Hidden`. `RunFinalizer` adds `could not
hide the workspace git directory: <message>` to the errors of the run, after the messages that are already there.
`record.json` joins them into its `error` field, see [Run records](run-records.md#errors). `RunOnceCommand` also prints a
warning on stderr that names the workspace when `RunReport.RetainedWorkspace` says `StillPresent`. `HasGitEntry` answers
yes when the root cannot be searched, because it cannot see inside.

#### Opening a workspace after the agent ran

The agent can write the workspace's `.git`. `VerifiedWorkspaceRepository.Open(workspace)` is therefore the only place
that constructs a `Repository` on a workspace path. It calls `WorkspaceGitVerifier.Verify`, constructs the
repository, checks where it resolves and throws `UntrustedWorkspaceException` when any of these is true. It refuses
these cases and does not claim to stop any other way of redirecting git.

| Rejected | Why |
|---|---|
| `<ws>/.git` is not a directory, or is a symbolic link | a gitfile (`gitdir: ...`) or a symlink points the repository at another location |
| any entry under `<ws>/.git` is a symbolic link, dangling or not | a link such as `objects` pointing at another repository would make its objects readable and writable |
| an entry exists at `<ws>/.git/objects/info/alternates` | objects would be read from another repository |
| an entry exists at `<ws>/.git/commondir` | the repository would take its refs and objects from another repository |
| `repo.Info.Path` is not `<ws>/.git/` | the opened repository resolves to a different git directory |
| `repo.Info.WorkingDirectory` is not `<ws>/` | `core.worktree` in the config would make staging pick up files outside the workspace |

The first four rows are checks of `WorkspaceGitVerifier.Verify(workspaceRoot)`, which runs before any repository
exists. The last two need the constructed `Repository`, so `Open` runs them and disposes the repository before it
throws. Both paths are compared as full paths with a trailing directory separator. The caller disposes the
`VerifiedWorkspaceRepository`, which disposes the repository.

The guarantee that the agent-written `.git` is untrusted has three layers, because C# cannot forbid a constructor
call inside an assembly that references the library.

1. The core cannot open a repository. LibGit2Sharp is referenced only by `Cade.Adapters.Local`, so `Cade.Domain`,
   `Cade.Application` and the other adapters cannot name `Repository`. A package reference flows to every project
   that references `Cade.Adapters.Local`, which are `Cade.Worker` and the tests. The Worker can therefore still name
   `Repository`, but no code in it does, and the row of `ProjectRules.All` for the Worker does not allow LibGit2Sharp.
2. The port hands out no repository. Every member of `IWorkspaceGit` takes the domain `Workspace` and returns a domain
   or application value, so a caller never opens anything and cannot skip the verification.
3. Inside the adapter, a type carries the proof. `VerifiedWorkspaceRepository` is `internal sealed` with a private
   constructor and one factory, `Open`. `WorkspaceCommitter`, `CommitSecretScanner` and `BranchPusher` take a
   `VerifiedWorkspaceRepository` and never a `Repository`, so the compiler rejects committing, scanning
   or pushing without one. The committer and the scanner read only the branch and the base commit of the `Workspace`.
   `BranchPusher` takes the verified repository as proof that the opening succeeded, and it still fetches from the
   workspace path as before. Only `GitWorkspaceGit` calls `Open`, and each of its three members opens its own, so a run
   opens the workspace three times.

What remains is a rule. Code in `Cade.Adapters.Local` must not construct a `Repository` on a workspace path outside
`VerifiedWorkspaceRepository.Open`. Six types construct one legitimately.

| Type | Opens |
|---|---|
| `VerifiedWorkspaceRepository` | the workspace, after verification |
| `WorkspaceCloner` | the fresh clone, before the agent runs |
| `RepositoryMirror` | the mirror |
| `BranchPusher` | its own scratch bare repository |
| `GitHarness` | the CADE repository |
| `GitConfigCommitAuthor` | the CADE repository |

`RepositoryConstructionTests` keeps the rule. It reads the compiled IL of `Cade.Adapters.Local` with framework
reflection and fails, naming the type, when any type outside this list calls a `LibGit2Sharp.Repository` constructor.
Because it reads IL, it sees every source form, including `new Repository(...)`, a target-typed `new(...)`, an alias,
a fully qualified name, a lambda and an async method. A lambda or a state machine counts for the type that wrote it.
It cannot see a construction through reflection, and it cannot tell which path one of the six types passes, so "only
on its own path" stays a review rule for those six. The test compares the six names as strings. A second test
requires the scan to find `VerifiedWorkspaceRepository`, so a scan that sees nothing cannot pass.

### Commit

`GitWorkspaceGit.CommitChanges(workspace, message, author, when)` turns the workspace into one commit and returns its
`CommitId`. It runs after the sandbox container is removed (`SandboxSession` removes it in a `finally` block).
Verification holds only while nothing else can write the workspace. The steps are the callers. `CommitChangesStep`
calls `CommitChanges`, `ScanCommitStep` calls `FindSecret` with the needles from `SecretScanPolicy.NeedlesFor`, and
`PushBranchStep` calls `PushBranchAsync`. All of them run only after `AgentRunner.RunAsync` has returned, and the run
opens the workspace in no other way.

1. `VerifiedWorkspaceRepository.Open(workspace)` opens the repository, or throws `UntrustedWorkspaceException` and
   nothing is changed. `WorkspaceCommitter.CommitAll` does the rest on that repository.
2. `refs/heads/<workspace.Branch>` is set to `workspace.BaseCommit`, creating it when the agent deleted it, and `HEAD`
   is pointed at it. The index and the working tree are not touched. This folds every commit the agent made, and it
   undoes a checkout of another branch, because the files stay as the agent left them. A base commit that is missing
   from the workspace throws `InvalidOperationException`.
3. `Commands.Stage(repo, "*")` stages every change that git does not ignore, deletions included.
4. A tree is written from the index. When it equals the tree of the base commit, `CommitChanges` returns `null` and
   `HEAD` stays at the base commit. Otherwise `repo.ObjectDatabase.CreateCommit` makes a commit with the base commit
   as its only parent and the signature `new Signature(author.Name, author.Email, when)` as author and committer,
   `refs/heads/<workspace.Branch>` is moved to it, and the method returns its `CommitId`. The commit is built from
   the tree and the parent list directly, not with `repo.Commit`, because `repo.Commit` reads repository state such
   as `.git/MERGE_HEAD` and would add a parent the agent wrote there.

The message is the `TaskTitle` of the task. The author is a `CommitAuthor`, which `RunPreparation` reads through
`ICommitAuthorSource.Read()` (`src/Cade.Application/Ports/ICommitAuthorSource.cs`) before the run starts, and
`CommitChangesStep` takes it from `PreparedRun.Author`.
`GitConfigCommitAuthor` in `src/Cade.Adapters.Local/Harness/` implements it. It discovers the repository that holds the
harness folder with `Repository.Discover`, builds a signature from that repository's effective git config, local first
and then global, and returns only its name and email. It throws `InvalidInputException` with `git user.name and
user.email must be set` when either value is missing, and with `'<path>' is not inside a git repository.` when the
harness folder is not inside one. The time of the commit is the `when` argument of `CommitChanges`, which is
`GetUtcNow()` of the `TimeProvider` that `CommitChangesStep` receives. The sandbox holds no identity, so the one commit
of a run carries the owner's name. The agent's own `.git` is untrusted, which is why step 1 comes first.

### Secret scan

`GitWorkspaceGit.FindSecret(workspace, commit, needles)` opens its own verified repository and passes it to
`CommitSecretScanner.Find`. The steps and the needles are in [Run records](run-records.md#secret-scan). The scanner
compares the base tree with the tree of the commit through `repo.Diff.Compare<TreeChanges>` and passes no options. Rename
detection therefore follows `diff.renames` in the workspace config, which the agent can write. With detection off, a
rename shows as a deletion plus an addition, and the scan skips a deleted path. That cannot hide a value the agent
added, because the old path already exists in the base commit. The scanner does not force detection.

### Push

`GitWorkspaceGit.PushBranchAsync(workspace, target, ct)` publishes the agent branch. `RemoteTarget` holds a `RemoteUrl`
and optional `RemoteCredentials`, a user name and a `Secret`. The `ToString` of the credentials shows the key name and
never the value. `PushBranchStep` gets the target from `IRepositoryHost.PushTarget`.
`BranchPusher.Push(verified, workspace, target)` does the work.

1. `VerifiedWorkspaceRepository.Open(workspace)` runs first and its result is the argument of `Push`. The branch is an
   `AgentBranch`, so the type already guarantees that it starts with `agent/` and has at least one character after
   it, and a push outside `agent/` cannot be asked for. The refspec is built from that typed branch.
2. A temporary bare repository is created with `Directory.CreateTempSubdirectory("cade-push-")`. It gets the remote
   `workspace` with the workspace path and fetches `+refs/heads/<branch>:refs/heads/<branch>` from it.
3. The remote `origin` is added with the URL of the target, and the same refspec is pushed with the leading `+`, so the
   push is forced. Forcing is safe because the branch belongs to the agent, and a rerun of a task replaces its earlier
   commit. The credentials handler returns the user name and the value of the password. Without credentials there is
   no handler, which is enough for a local remote.
4. libgit2 reports a ref the remote refused only through `PushOptions.OnPushStatusError`, and `Push` itself returns
   normally. The pusher collects each reference with its message and throws `PushRejectedException` naming them
   when any arrived.
5. The temporary directory is deleted in a `finally` block.

`PushBranchAsync` runs the synchronous push and returns a completed task. The push and the fetch into the temporary
repository stop when the token is cancelled, see [Cancellation](#cancellation).

The push never goes through the workspace's own repository, because the agent can write its `.git/config`. A
`url.<base>.insteadOf` entry there would redirect the push, and the GitHub token with it, to another host. The
temporary repository has a config that only the orchestrator wrote, so nothing from the workspace plays a part in
the push. LibGit2Sharp runs no git hooks,
filter drivers or `core.fsmonitor`, so the worker never starts the `git` CLI on a workspace.

`AgentBranch` in `src/Cade.Domain/Repositories/AgentBranch.cs` is the one source of the `agent/` prefix.
`AgentBranch.For(task)` builds the branch name `agent/<taskId>` and `AgentBranch.Prefix` is `agent/`. `Run` holds that
branch, `CreateWorkspaceStep` puts it in the `WorkspaceRequest`, and `WorkspaceCloner.Clone` creates it in the
workspace.

### Repository host

`IRepositoryHost` in `src/Cade.Application/Ports/IRepositoryHost.cs` is the port for everything that is specific to
the host of the repository. `GitHubRepositoryHost` in `src/Cade.Adapters.GitHub/` implements it. It reads
`GitHubOptions` through `IOptions<GitHubOptions>`.

| Member | What it does |
|---|---|
| `CloneUrl(repository)` | formats `GitHubOptions.CloneUrlTemplate` with `CultureInfo.InvariantCulture`, where `{0}` is `<owner>/<name>`, and returns a `RemoteUrl`. `CreateWorkspaceStep` puts it in the `WorkspaceRequest`, so the mirror fetches from it |
| `PushTarget(repository, secrets)` | returns a `RemoteTarget` with the clone URL and a `RemoteCredentials`. The user name is the repository owner and the password is `secrets.Get(GitHubSecretKeys.Token)` |
| `FindOpenPullRequestAsync(draft, secrets, ct)` | returns the URL of an open pull request for the draft, or `null` |
| `CreatePullRequestAsync(draft, secrets, ct)` | creates the pull request and returns its URL |

`PullRequestDraft` in `src/Cade.Domain/Repositories/` carries the `RepositoryId`, the head `AgentBranch`, the base
`BranchName`, the `TaskTitle` and the body. The host reads the token from the `SecretSet`
at each call. The text of a `RemoteTarget` shows the secret as `CADE_GITHUB_TOKEN(***)`.

The body is built by `PullRequestBody.Build(task, identity, provenance, agent)` in
`src/Cade.Application/Delivery/PullRequestBody.cs`. It takes the `TaskSpec`, the `RunIdentity` and `RunProvenance` of
the run and the `AgentTelemetry` of the agent. It takes no `RunResult`, so `OpenPullRequestStep` can build it before the
pull request exists. The rows of the table are in [Run records](run-records.md#pull-request-body).

Both pull request calls build a new Octokit `GitHubClient` with the `cade` product header, the base address
`GitHubOptions.ApiBaseUrl` and the token as credentials. Each awaits Octokit through `WaitAsync(ct)`.

1. `FindOpenPullRequestAsync` lists open pull requests with `PullRequest.GetAllForRepository(owner, name, request)`.
   The request filters on state `Open`, on the head `<owner>:<head>` and on the base branch. It returns the `HtmlUrl`
   of the first one, or `null` when the list is empty.
2. `CreatePullRequestAsync` calls `PullRequest.Create(owner, name, new NewPullRequest(title, head, base) { Body = body })`
   and returns the `HtmlUrl` of the new pull request.

`OpenPullRequestStep` calls the find first and the create only when it returned `null`, so a rerun of a task stays on
the same pull request, because the force push already updated its branch. The token is the owner's fine-grained token.

## Cancellation

The cancellation token of the run reaches the three network transfers of git. `GitWorkspaceStore.CreateAsync` checks it
before the mirror fetch and before the clone, and `BranchPusher.Push` checks it before it creates the temporary
repository. During a transfer, `RepositoryMirror`, `WorkspaceCloner` and `BranchPusher` set `OnTransferProgress` on the
fetch options, and the pusher also sets `OnPushTransferProgress`. Each handler returns `false` once the token is
cancelled, which tells libgit2 to abort the transfer. LibGit2Sharp reports that abort as `UserCancelledException`, and
the three classes turn it into `OperationCanceledException` when the token is cancelled. `RunService` ends such a run
with `Cancelled`. The commit and the secret scan take no token, since they are local and short.

A cancel during the mirror fetch leaves the mirror as the fetch left it, and the next run fetches again. A cancel
during the clone returns no workspace to the run. A cancel during the push leaves the temporary repository to the
`finally` block of the pusher, and the remote may or may not have received the branch, so a rerun of the task forces
the branch again.

## Failure modes

| Situation | Result |
|---|---|
| `<DataRoot>/workspaces/<runId>` already exists | `CreateAsync` throws `InvalidOperationException` before it clones |
| The agent replaces `.git` with a file or a symlink, sets `core.worktree`, adds alternates or `commondir`, or links an entry inside `.git` | `VerifiedWorkspaceRepository.Open` throws `UntrustedWorkspaceException`, so no member of `IWorkspaceGit` changes anything |
| `CommitChanges` finds no difference from the base commit | it returns `null` and `HEAD` stays at the base commit |
| The agent commits, deletes `agent/<taskId>` or checks out another branch | `CommitChanges` resets the branch to the base commit and commits once on it |
| `user.name` or `user.email` is not set | `GitConfigCommitAuthor.Read` throws `InvalidInputException` when `RunPreparation` reads the author, so the command exits with 3 before any container, run id or record exists |
| The agent writes `.git/MERGE_HEAD` | the commit still has the base commit as its only parent |
| The remote refuses the ref, for example because `refs/heads/agent/<taskId>.lock` exists there | `PushBranchAsync` throws `PushRejectedException` naming the reference and the message |
| A branch is not under `agent/`, or is exactly `agent/` | `AgentBranch.Parse` throws `InvalidInputException`, so no such `Workspace` exists to push |
| The agent adds `url.<base>.insteadOf` to the workspace config | the push ignores it, because it goes through the temporary repository |
| The token is cancelled during the mirror fetch, the clone or the push | The transfer stops and an `OperationCanceledException` reaches `RunService`, which ends the run with `Cancelled`, see [Cancellation](#cancellation) |
| A run keeps its workspace | the top-level `.git` is renamed to `.git.untrusted`, which removes only the most obvious trigger. The agent can plant a bare repository layout at the root or in any folder, and host git reads its config. Never run git or open a git-aware tool anywhere in a kept workspace, because it would run the agent's `core.fsmonitor`, `core.pager` or hooks on the host |
| The delete of a finished run's workspace fails | the outcome and the pull request stay, `error` of `record.json` starts with `could not delete the workspace: <message>`, and `Retain` renames the `.git` of the leftover workspace to `.git.untrusted` |
| The rename of `.git` fails | `Retain` returns the message in `HideFailure`, the outcome is unchanged, `error` of `record.json` names the failure (after an earlier message, if there is one) and `RunOnceCommand` prints a warning on stderr with the workspace path |

## Tests

`tests/Cade.Tests/Adapters/Local/` and `tests/Cade.Tests/Architecture/` need no Docker and no network. Every test builds its
repositories with `TempRepo` in `tests/Cade.Tests/Support/` under a temporary directory, so these tests belong to
the "everything else" category of [Testing](testing.md).

| Test | What it proves |
|---|---|
| `Mirror_is_created_then_fetched` | the first call creates the mirror and the second brings in a new commit |
| `Mirror_tracks_every_branch` | a second branch of the source appears in `refs/heads/` of the mirror |
| `Workspace_starts_on_agent_branch_at_base_commit` | the branch is `agent/t1`, `HEAD` and `BaseCommit` equal the source's `main`, the files are checked out |
| `Workspace_has_no_alternates` | the clone has no `objects/info/alternates` |
| `Cancelled_token_creates_no_workspace` | `CreateAsync` with a cancelled token throws `OperationCanceledException` and creates neither the workspace nor the mirror |
| `Create_throws_when_the_run_directory_exists` | a second `CreateAsync` with the same run id throws `InvalidOperationException` |
| `Workspace_shares_no_object_files_with_the_mirror` | `find -links +1` over the workspace's objects prints nothing |
| `Workspace_has_no_origin_remote` | the workspace has no remote |
| `Reads_identity_from_repository_config` | `GitConfigCommitAuthor.Read` returns the local `user.name` and `user.email` |
| `Non_agent_branches_are_rejected` | `main`, `feature/x`, `agentx/1` and `agent/` are refused by `AgentBranch.Parse` with `InvalidInputException` |
| `Agent_branch_is_accepted` | `agent/t1` passes `AgentBranch.Parse` |
| `For_builds_the_agent_branch` | `AgentBranch.For` of the task id `t1` gives `agent/t1` |
| `Rejects_empty_whitespace_and_control_characters` | `BranchName.Parse` refuses an empty name, a space, a newline and a tab |
| `Accepts_a_branch_with_slashes_and_dots` | `release/1.0` is a valid `BranchName` |
| `All_changes_become_one_commit_by_the_given_author` | a changed and a new file make one commit on the base commit with the given author, committer and message |
| `Agent_commits_are_folded_into_one_commit` | two commits made in the workspace end as one commit on the base commit |
| `No_changes_returns_null_and_leaves_head_at_base` | an untouched workspace gives `null` and `HEAD` at the base commit |
| `Commit_lands_on_the_agent_branch_after_the_agent_checked_out_another` | after a checkout of another branch the commit is on `agent/t1` and `HEAD` points at it |
| `Commit_rejects_core_worktree_in_the_workspace_config` | `core.worktree` makes `CommitChanges` throw `UntrustedWorkspaceException` and `agent/t1` stays at the base commit |
| `Merge_head_written_by_the_agent_adds_no_parent` | a `.git/MERGE_HEAD` naming an agent commit does not become a second parent |
| `Ignored_files_are_not_committed` | a file under an ignored `bin/` is left out and a plain file is committed |
| `Cancelled_token_pushes_nothing` | a push with a cancelled token throws `OperationCanceledException` and the remote has no agent branch |
| `Rejected_push_throws` | a `refs/heads/agent/t1.lock` file in the remote makes the push throw `PushRejectedException` |
| `Agent_branch_is_force_pushed_to_a_local_bare_remote` | a push and a push after an amend both leave the remote branch at the workspace `HEAD` |
| `HideAgentGit_renames_a_git_directory` | `Retain` reports `Hidden` with no failure, `.git` is gone and `.git.untrusted/HEAD` exists |
| `HideAgentGit_renames_a_git_file_without_reading_it` | a gitfile is moved to `.git.untrusted` |
| `HideAgentGit_renames_a_symlink_without_following_it` | a symlink to a directory is moved as a link and its target is untouched |
| `HideAgentGit_renames_a_dangling_symlink` | a link to a missing target is moved as a link |
| `HideAgentGit_replaces_an_entry_the_agent_left_at_the_target_name` | a non-empty `.git.untrusted` directory made by the agent is replaced by the real `.git` |
| `HideAgentGit_works_when_the_agent_made_the_workspace_root_read_only` | a workspace root with mode 555 is hidden |
| `HideAgentGit_works_when_the_agent_removed_all_access_to_the_workspace_root` | a workspace root with mode 000 that holds `.git` is hidden |
| `HasGitEntry_is_true_when_the_workspace_root_cannot_be_searched` | `WorkspaceRetention.HasGitEntry` counts a root with mode 000 as having a `.git` entry |
| `HideAgentGit_replaces_a_squatter_that_contains_a_read_only_directory` | a squatter `.git.untrusted` with read-only subdirectories is removed and `.git` is hidden |
| `HideAgentGit_does_nothing_without_a_git_entry` | no `.git` means no change and no error |
| `Retain_of_a_missing_directory_reports_Hidden` | a workspace whose directory does not exist is reported `Hidden` and nothing is created |
| `Discard_deletes_the_workspace_directory` | `Discard` removes the directory |
| `Push_ignores_remote_redirects_in_the_workspace_config` | an `insteadOf` entry in the workspace config does not move the push to the decoy repository |
| `Fresh_workspace_is_accepted` | a clean workspace is committed through the port and its `HEAD` is `agent/t1` |
| `Every_member_rejects_an_untrusted_git_directory` | 18 rows, each of `CommitChanges`, `FindSecret` and `PushBranchAsync` against `core.worktree`, a `.git` file, a symlinked `.git`, alternates, `commondir` and a symlink inside `.git` throws `UntrustedWorkspaceException`, and the refs of the workspace and of the other repositories stay as they were and the remote stays empty |
| `Only_the_allowed_types_construct_a_repository` | no type of `Cade.Adapters.Local` outside the six allowed ones constructs a `LibGit2Sharp.Repository` |
| `The_scan_finds_the_verified_opener` | the IL scan finds `VerifiedWorkspaceRepository`, so a scan that sees nothing cannot pass |

`tests/Cade.Tests/Adapters/GitHub/GitHubRepositoryHostTests.cs` needs no network.

| Test | What it proves |
|---|---|
| `Clone_url_follows_the_template` | `test/sample` with the default template gives `https://github.com/test/sample.git` |
| `Push_target_uses_the_owner_and_the_token` | the user name is `test` and the password is the GitHub token |
| `Push_target_text_hides_the_token` | the text of the `RemoteTarget` does not contain the token |

The two pull request calls have no automated test, because they talk to GitHub.

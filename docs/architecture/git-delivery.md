# Git delivery

## Purpose

This page describes the host-side git pieces of a run. A bare mirror keeps a local copy of the target repository,
and a fresh workspace is cloned from it for each run. The sandbox mounts that workspace and the agent edits files
in it. After the sandbox is gone, the orchestrator turns the workspace into one commit, pushes the agent branch and
opens or reuses a pull request. The mirror, the clone and the retention of a kept workspace are in
`src/Cade.Adapters.Local/Workspaces/` behind the port `IWorkspaceStore`. The verified opening of a workspace is in
`src/Cade.Worker/Git/` and the commit, scan and push are in `src/Cade.Worker/Delivery/`.

## How it works

```mermaid
flowchart LR
    G[Target repository] -->|fetch| M[Bare mirror]
    M -->|file:// clone| W[Workspace]
    W -->|mounted at /workspace| S[Sandbox]
    W -->|OpenVerified| O[Orchestrator]
    O -->|CommitAll| C[One commit]
    C -->|fetch| T[Temporary bare repository]
    T -->|force push| R[Remote agent branch]
    R -->|OpenOrReuseAsync| P[Pull request]
```

### Mirror

The sandbox never reaches GitHub, so the worker first keeps a local copy of the repository and
clones every workspace from it. `RepositoryMirror.EnsureUpToDate(cloneUrl, repository)` does this and returns the
path of the mirror, `<DataRoot>/mirrors/<owner>/<name>.git`. `StorageLayout.MirrorFor(repository)` builds that path.

- When the mirror does not exist, it is created with `Repository.Init(path, isBare: true)` and gets the remote
  `origin` with `cloneUrl`.
- Every call then fetches `origin` with `Prune` set, so a branch deleted upstream disappears from the mirror.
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
thread, and the method does not observe its cancellation token. `Clone` throws `InvalidOperationException` when the
directory already exists, so two runs never share a workspace. The result is a `Workspace` record with the
`WorkspaceLocation`, the `AgentBranch` and the `CommitId` of the base commit.

1. The mirror is cloned from `"file://" + mirrorPath` on the base branch. A clone from a plain local path would
   hardlink the mirror's object files, and the sandbox user could then rewrite files that belong to the mirror. The
   `file://` URL makes libgit2 copy the objects instead, so the workspace shares no file with the mirror.
2. The remote `origin` is removed. Its URL is a path on the host, which means nothing inside the sandbox.
3. The base commit is read from `HEAD`, then the branch of the request is created and checked out. The base commit is
   the commit the run started from.

`Discard(workspace)` removes the directory with everything in it, and does nothing when the directory is gone.

`Retain(workspace)` is for a workspace that stays on disk. It renames the workspace's `.git` entry to `.git.untrusted`
(`WorkspaceRetention.HiddenGitName`) and returns a `RetainedWorkspace`. `RunOnce` calls it for every workspace it
keeps, that is after `TimedOut`, `AgentFailed` and `OrchestratorError`. A kept workspace is meant to be read by the
owner, and a git command there would run the `core.fsmonitor`, `core.pager` or hook the agent wrote into
`.git/config`. The rename removes only that most obvious trigger. The agent can plant a bare repository layout
(`HEAD`, `objects/`, `refs/`, `config`) at the workspace root or in any folder, and host git discovers it and reads
its config. The protection is the rule never to run git or open a git-aware tool anywhere in a kept workspace. The
entry is renamed without following it, so a directory, a gitfile and a symbolic link are moved as they are, a
dangling link included. When the workspace directory no longer exists, `Retain` returns `Hidden` and touches nothing.

The agent runs as the host user, so it can remove access to the workspace root, for example with mode 555 or 000.
Before it looks for `.git`, `Retain` gives the owner read, write and execute permission on the root. An entry
the agent left at `.git.untrusted` is deleted first, without following a link, and when it is a directory the owner
gets read, write and execute permission on it and on every directory inside it before the delete. A rename that still
fails does not throw. `Retain` returns the exception message in `HideFailure`, and `GitMetadata` is `StillPresent`
when `WorkspaceRetention.HasGitEntry` still answers yes or cannot decide, otherwise `Hidden`. `RunOnce` writes
`could not hide the workspace git directory: <message>` to `Error` of the record, appended to the message that is
already there. `Program` also prints a warning on stderr that names the workspace when a kept workspace still has a
`.git` entry. `HasGitEntry` answers yes when the root cannot be searched, because it cannot see inside.

#### Opening a workspace after the agent ran

The agent can write the workspace's `.git`.
The orchestrator therefore opens a workspace only through `Workspaces.OpenVerified(workspace)`, which throws
`InvalidOperationException` when any of these is true. It refuses these cases and does not claim to stop any other
way of redirecting git.

| Rejected | Why |
|---|---|
| `<ws>/.git` is not a directory, or is a symbolic link | a gitfile (`gitdir: ...`) or a symlink points the repository at another location |
| any entry under `<ws>/.git` is a symbolic link, dangling or not | a link such as `objects` pointing at another repository would make its objects readable and writable |
| an entry exists at `<ws>/.git/objects/info/alternates` | objects would be read from another repository |
| an entry exists at `<ws>/.git/commondir` | the repository would take its refs and objects from another repository |
| `repo.Info.Path` is not `<ws>/.git/` | the opened repository resolves to a different git directory |
| `repo.Info.WorkingDirectory` is not `<ws>/` | `core.worktree` in the config would make staging pick up files outside the workspace |

Both paths are compared as full paths with a trailing directory separator. The caller disposes the returned
`Repository`.

### Commit

`WorkspaceCommitter.CommitAll(workspace, message, author)` turns the workspace into one commit. It runs after the
sandbox container is removed (`SandboxSession` removes it in a `finally` block). `OpenVerified` is verify-then-open,
so its checks hold only while nothing else can write the workspace. `RunOnce` is the caller. It calls `CommitAll`,
then `CommitSecretScan.Find` with the needles from `SecretScanPolicy.NeedlesFor`, then `BranchPusher.Push` only after `AgentRunner.RunAsync` has returned, and it opens the
workspace in no other way.

1. `Workspaces.OpenVerified(workspace)` opens the repository, or throws `InvalidOperationException` and nothing
   is changed.
2. `refs/heads/<workspace.Branch>` is set to `workspace.BaseCommit`, creating it when the agent deleted it, and `HEAD`
   is pointed at it. The index and the working tree are not touched. This folds every commit the agent made, and it
   undoes a checkout of another branch, because the files stay as the agent left them.
3. `Commands.Stage(repo, "*")` stages every change that git does not ignore, deletions included.
4. A tree is written from the index. When it equals the tree of the base commit, `CommitAll` returns `null` and
   `HEAD` stays at the base commit. Otherwise `repo.ObjectDatabase.CreateCommit` makes a commit with the base commit
   as its only parent and the same signature as author and committer, `refs/heads/<workspace.Branch>` is moved to it,
   and the method returns its sha. The commit is built from the tree and the parent list directly, not with
   `repo.Commit`, because `repo.Commit` reads repository state such as `.git/MERGE_HEAD` and would add a parent the
   agent wrote there.

The author comes from `GitIdentity.Read(repositoryPath, when)`. It builds the signature from the repository's
effective git config, local first and then global, and throws `InvalidOperationException` with
`git user.name and user.email must be set` when either value is missing. The sandbox holds no identity, so the one
commit of a run carries the owner's name. The agent's own `.git` is untrusted, which is why step 1 comes first.

### Push

`BranchPusher.Push(workspace, remoteUrl)` publishes the agent branch. The constructor takes an optional LibGit2Sharp
`CredentialsHandler`.

1. `Workspaces.OpenVerified(workspace)` runs once more and its repository is disposed at once. The branch is an
   `AgentBranch`, so the type already guarantees that it starts with `agent/` and has at least one character after
   it, and a push outside `agent/` cannot be asked for.
2. A temporary bare repository is created with `Directory.CreateTempSubdirectory("cade-push-")`. It gets the remote
   `workspace` with the workspace path and fetches `+refs/heads/<branch>:refs/heads/<branch>` from it.
3. The remote `origin` is added with `remoteUrl`, and the same refspec is pushed with the leading `+`, so the push is
   forced. Forcing is safe because the branch belongs to the agent, and a rerun of a task replaces its earlier
   commit.
4. libgit2 reports a ref the remote refused only through `PushOptions.OnPushStatusError`, and `Push` itself returns
   normally. The pusher collects each reference with its message and throws `InvalidOperationException` naming them
   when any arrived.
5. The temporary directory is deleted in a `finally` block.

The push never goes through the workspace's own repository, because the agent can write its `.git/config`. A
`url.<base>.insteadOf` entry there would redirect the push, and the GitHub token with it, to another host. The
temporary repository has a config that only the orchestrator wrote, so nothing from the workspace plays a part in
the push. LibGit2Sharp runs no git hooks,
filter drivers or `core.fsmonitor`, so the worker never starts the `git` CLI on a workspace.

`AgentBranch` in `src/Cade.Domain/Repositories/AgentBranch.cs` is the one source of the `agent/` prefix.
`AgentBranch.For(task)` builds the branch name `agent/<taskId>` and `AgentBranch.Prefix` is `agent/`. `RunOnce` puts
that branch in the `WorkspaceRequest`, and `WorkspaceCloner.Clone` creates it in the workspace. The credentials handler is passed to `PushOptions.CredentialsProvider`, and `null` means no credentials, which is enough
for a local remote.

### Pull request

`IPullRequestOpener.OpenOrReuseAsync(draft, ct)` returns the URL of a pull request. `PullRequestDraft` carries the
owner, the repository, the head branch, the base branch, the title and the body. `GitHubPullRequestOpener(token)` is
the implementation, and it uses Octokit with the `cade` product header and the token as credentials.

1. It lists open pull requests with `PullRequest.GetAllForRepository(owner, repo, request)`. The request filters on
   state `Open`, on the head `<owner>:<head>` and on the base branch.
2. When the list is not empty, it returns the `HtmlUrl` of the first pull request, and nothing is created.
3. Otherwise it calls `PullRequest.Create(owner, repo, new NewPullRequest(title, head, base) { Body = body })` and
   returns the `HtmlUrl` of the new pull request.

Reuse by head and base keeps a rerun of a task on the same pull request, because the force push already updated its
branch. The token is the owner's fine-grained token.

## Failure modes

| Situation | Result |
|---|---|
| `<DataRoot>/workspaces/<runId>` already exists | `CreateAsync` throws `InvalidOperationException` before it clones |
| The agent replaces `.git` with a file or a symlink, sets `core.worktree`, adds alternates or `commondir`, or links an entry inside `.git` | `OpenVerified` throws `InvalidOperationException` |
| `CommitAll` finds no difference from the base commit | it returns `null` and `HEAD` stays at the base commit |
| The agent commits, deletes `agent/<taskId>` or checks out another branch | `CommitAll` resets the branch to the base commit and commits once on it |
| `user.name` or `user.email` is not set | `GitIdentity.Read` throws `InvalidOperationException` |
| The agent writes `.git/MERGE_HEAD` | the commit still has the base commit as its only parent |
| The remote refuses the ref, for example because `refs/heads/agent/<taskId>.lock` exists there | `Push` throws `InvalidOperationException` naming the reference and the message |
| A branch is not under `agent/`, or is exactly `agent/` | `AgentBranch.Parse` throws `InvalidInputException`, so no such `Workspace` exists to push |
| The agent adds `url.<base>.insteadOf` to the workspace config | the push ignores it, because it goes through the temporary repository |
| A run keeps its workspace | the top-level `.git` is renamed to `.git.untrusted`, which removes only the most obvious trigger. The agent can plant a bare repository layout at the root or in any folder, and host git reads its config. Never run git or open a git-aware tool anywhere in a kept workspace, because it would run the agent's `core.fsmonitor`, `core.pager` or hooks on the host |
| The rename of `.git` fails | `Retain` returns the message in `HideFailure`, the outcome is unchanged, `Error` of the record names the failure (after an earlier message, if there is one) and `Program` prints a warning on stderr with the workspace path |

## Tests

`tests/Cade.Tests/Adapters/Local/`, `tests/Cade.Tests/Git/` and `tests/Cade.Tests/Delivery/` need no Docker and no network. Every test builds its
repositories with `TempRepo` in `tests/Cade.Tests/Support/` under a temporary directory, so these tests belong to
the "everything else" category of [Testing](testing.md).

| Test | What it proves |
|---|---|
| `Mirror_is_created_then_fetched` | the first call creates the mirror and the second brings in a new commit |
| `Mirror_tracks_every_branch` | a second branch of the source appears in `refs/heads/` of the mirror |
| `Workspace_starts_on_agent_branch_at_base_commit` | the branch is `agent/t1`, `HEAD` and `BaseCommit` equal the source's `main`, the files are checked out |
| `Workspace_has_no_alternates` | the clone has no `objects/info/alternates` |
| `Create_throws_when_the_run_directory_exists` | a second `CreateAsync` with the same run id throws `InvalidOperationException` |
| `Workspace_shares_no_object_files_with_the_mirror` | `find -links +1` over the workspace's objects prints nothing |
| `Workspace_has_no_origin_remote` | the workspace has no remote |
| `OpenVerified_accepts_a_fresh_workspace` | a clean workspace opens on `agent/t1` |
| `OpenVerified_rejects_core_worktree` | `core.worktree` pointing elsewhere is refused |
| `OpenVerified_rejects_a_git_file` | a `.git` file with a `gitdir:` line is refused |
| `OpenVerified_rejects_a_symlinked_git_directory` | a `.git` symlink to a moved directory is refused |
| `OpenVerified_rejects_alternates` | an `alternates` file is refused |
| `OpenVerified_rejects_commondir` | a `commondir` file with a relative path to another repository is refused |
| `OpenVerified_rejects_a_symlink_inside_git` | `.git/objects` replaced by a symlink to another repository's objects is refused |
| `Reads_identity_from_repository_config` | `GitIdentity.Read` returns the local `user.name` and `user.email` |
| `Non_agent_branches_are_rejected` | `main`, `feature/x`, `agentx/1` and `agent/` are refused by `AgentBranch.Parse` with `InvalidInputException` |
| `Agent_branch_is_accepted` | `agent/t1` passes `AgentBranch.Parse` |
| `For_builds_the_agent_branch` | `AgentBranch.For` of the task id `t1` gives `agent/t1` |
| `Rejects_empty_whitespace_and_control_characters` | `BranchName.Parse` refuses an empty name, a space, a newline and a tab |
| `Accepts_a_branch_with_slashes_and_dots` | `release/1.0` is a valid `BranchName` |
| `All_changes_become_one_commit_by_the_given_author` | a changed and a new file make one commit on the base commit with the given author, committer and message |
| `Agent_commits_are_folded_into_one_commit` | two commits made in the workspace end as one commit on the base commit |
| `No_changes_returns_null_and_leaves_head_at_base` | an untouched workspace gives `null` and `HEAD` at the base commit |
| `Commit_lands_on_the_agent_branch_after_the_agent_checked_out_another` | after a checkout of another branch the commit is on `agent/t1` and `HEAD` points at it |
| `Commit_rejects_core_worktree_in_the_workspace_config` | `core.worktree` makes `CommitAll` throw and `agent/t1` stays at the base commit |
| `Merge_head_written_by_the_agent_adds_no_parent` | a `.git/MERGE_HEAD` naming an agent commit does not become a second parent |
| `Ignored_files_are_not_committed` | a file under an ignored `bin/` is left out and a plain file is committed |
| `Rejected_push_throws` | a `refs/heads/agent/t1.lock` file in the remote makes the push throw |
| `Agent_branch_is_force_pushed_to_a_local_bare_remote` | a push and a push after an amend both leave the remote branch at the workspace `HEAD` |
| `HideAgentGit_renames_a_git_directory` | `Retain` reports `Hidden` with no failure, `.git` is gone and `.git.untrusted/HEAD` exists |
| `HideAgentGit_renames_a_git_file_without_reading_it` | a gitfile is moved to `.git.untrusted` |
| `HideAgentGit_renames_a_symlink_without_following_it` | a symlink to a directory is moved as a link and its target is untouched |
| `HideAgentGit_renames_a_dangling_symlink` | a link to a missing target is moved as a link |
| `HideAgentGit_replaces_an_entry_the_agent_left_at_the_target_name` | a non-empty `.git.untrusted` directory made by the agent is replaced by the real `.git` |
| `HideAgentGit_works_when_the_agent_made_the_workspace_root_read_only` | a workspace root with mode 555 is hidden |
| `HideAgentGit_works_when_the_agent_removed_all_access_to_the_workspace_root` | a workspace root with mode 000 that holds `.git` is hidden |
| `HasGitEntry_is_true_when_the_workspace_root_cannot_be_searched` | `WorkspaceRetention.HasGitEntry` counts a root with mode 000 as having a `.git` entry |
| `Retain_of_a_missing_directory_reports_Hidden` | a workspace whose directory does not exist is reported `Hidden` and nothing is created |
| `Discard_deletes_the_workspace_directory` | `Discard` removes the directory |
| `HideAgentGit_replaces_a_squatter_that_contains_a_read_only_directory` | a squatter `.git.untrusted` with read-only subdirectories is removed and `.git` is hidden |
| `HideAgentGit_does_nothing_without_a_git_entry` | no `.git` means no change and no error |
| `Push_ignores_remote_redirects_in_the_workspace_config` | an `insteadOf` entry in the workspace config does not move the push to the decoy repository |

`GitHubPullRequestOpener` has no automated test, because it talks to GitHub.

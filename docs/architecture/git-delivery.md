# Git delivery

## Purpose

This page describes the host-side git pieces of a run. A bare mirror keeps a local copy of the target repository,
and a fresh workspace is cloned from it for each run. The sandbox mounts that workspace and the agent edits files
in it. The code is in `src/Apss.Worker/Git/`. Committing and pushing the result are not part of this page.

## How it works

```mermaid
flowchart LR
    G[Target repository] -->|fetch| M[Bare mirror]
    M -->|file:// clone| W[Workspace]
    W -->|mounted at /workspace| S[Sandbox]
    W -->|OpenVerified| O[Orchestrator]
```

### Mirror

The sandbox never reaches GitHub (design 6.5), so the worker first keeps a local copy of the repository and
clones every workspace from it. `RepoMirror.EnsureUpToDate(cloneUrl, ownerAndName)` does this and returns the path
of the mirror, `<mirrorsRoot>/<owner>/<name>.git`.

- When the mirror does not exist, it is created with `Repository.Init(path, isBare: true)` and gets the remote
  `origin` with `cloneUrl`.
- Every call then fetches `origin` with `Prune` set, so a branch deleted upstream disappears from the mirror.
- The fetch refspec is `+refs/heads/*:refs/heads/*`. Upstream branches land directly in `refs/heads/*` of the
  mirror, and no `refs/remotes/*` namespace exists. A forced update upstream is accepted because of the leading `+`.

The remote is added only when the mirror is created. A later call with another `cloneUrl` for the same
`ownerAndName` still fetches from the URL stored first. The mirror's own `HEAD` is never used, because a workspace
names its base branch explicitly.

### Workspace

`Workspaces.Create(mirrorPath, workspacesRoot, taskId, baseBranch, runId)` gives each run its own directory,
`<workspacesRoot>/<runId>`. It throws `InvalidOperationException` when that directory already exists, so two runs
never share a workspace. The result is a `Workspace` record with the path, the branch `agent/<taskId>`, the base
commit, the run id and the task id.

1. The mirror is cloned from `"file://" + mirrorPath` on `baseBranch`. A clone from a plain local path would
   hardlink the mirror's object files, and the sandbox user could then rewrite files that belong to the mirror. The
   `file://` URL makes libgit2 copy the objects instead, so the workspace shares no file with the mirror.
2. The remote `origin` is removed. Its URL is a path on the host, which means nothing inside the sandbox.
3. `BaseCommit` is read from `HEAD`, then `agent/<taskId>` is created and checked out. The base commit is the commit
   the run started from.

`Workspaces.Delete(workspace)` removes the directory with everything in it.

#### Opening a workspace after the agent ran

The agent can write the workspace's `.git` ([ADR 0019](../decisions/0019-workspace-git-metadata-is-untrusted.md)).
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

## Failure modes

| Situation | Result |
|---|---|
| `<workspacesRoot>/<runId>` already exists | `Create` throws `InvalidOperationException` before it clones |
| The agent replaces `.git` with a file or a symlink, sets `core.worktree`, adds alternates or `commondir`, or links an entry inside `.git` | `OpenVerified` throws `InvalidOperationException` |

## Tests

`tests/Apss.Tests/Git/` needs no Docker and no network. Every test builds its repositories with `TempRepo` in
`tests/Apss.Tests/Support/` under a temporary directory, so these tests belong to the "everything else" category of
[Testing](testing.md).

| Test | What it proves |
|---|---|
| `Mirror_is_created_then_fetched` | the first call creates the mirror and the second brings in a new commit |
| `Mirror_tracks_every_branch` | a second branch of the source appears in `refs/heads/` of the mirror |
| `Workspace_starts_on_agent_branch_at_base_commit` | the branch is `agent/t1`, `HEAD` and `BaseCommit` equal the source's `main`, the files are checked out |
| `Workspace_has_no_alternates` | the clone has no `objects/info/alternates` |
| `Create_throws_when_the_run_directory_exists` | a second `Create` with the same run id throws |
| `Workspace_shares_no_object_files_with_the_mirror` | `find -links +1` over the workspace's objects prints nothing |
| `Workspace_has_no_origin_remote` | the workspace has no remote |
| `OpenVerified_accepts_a_fresh_workspace` | a clean workspace opens on `agent/t1` |
| `OpenVerified_rejects_core_worktree` | `core.worktree` pointing elsewhere is refused |
| `OpenVerified_rejects_a_git_file` | a `.git` file with a `gitdir:` line is refused |
| `OpenVerified_rejects_a_symlinked_git_directory` | a `.git` symlink to a moved directory is refused |
| `OpenVerified_rejects_alternates` | an `alternates` file is refused |
| `OpenVerified_rejects_commondir` | a `commondir` file with a relative path to another repository is refused |
| `OpenVerified_rejects_a_symlink_inside_git` | `.git/objects` replaced by a symlink to another repository's objects is refused |

## Decisions

- [ADR 0019. The agent-written `.git` is untrusted](../decisions/0019-workspace-git-metadata-is-untrusted.md)

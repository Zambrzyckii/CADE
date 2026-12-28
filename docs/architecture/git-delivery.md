# Git delivery

## Purpose

This page describes the host-side git pieces of a run. A bare mirror keeps a local copy of the target repository.
A fresh workspace is cloned from it for each run, and a second repository, the orchestrator's git directory, is
created next to it. A workspace can also start at an earlier commit of the same task, and a checkout holds the files of one
commit plus the `.git` of the fresh clone, see [Checkouts](#checkouts) and [Continued workspaces](#continued-workspaces). The sandbox mounts the workspace and the agent edits files in it. After the sandbox is gone, the
orchestrator turns the files of the workspace into one commit in its own git directory and scans that commit. The run
ends there. The push of the agent branch from that git directory and the pull request are outbox actions that the task
pipeline writes, see [Task pipeline](task-pipeline.md). Nothing ever opens the `.git` that the agent
can write. The mirror, the clone, the git directory and the archive of a workspace are in
`src/Cade.Adapters.Local/Workspaces/` behind the port `IWorkspaceStore`. The commit, the secret scan and the push are
in `src/Cade.Adapters.Local/WorkspaceGit/` behind the port `IWorkspaceGit`. Reading the files and the changes of a commit is there too. The clone URL, the push target and the pull
request are in `src/Cade.Adapters.GitHub/` behind the port `IRepositoryHost`. The reading of issues, pull requests,
labels and checks is in `src/Cade.Adapters.GitHub/Items/` behind the port `IItemHost`, and so are the writes of the
owner to them, see [Items of a repository](#items-of-a-repository).

## How it works

```mermaid
flowchart LR
    G[Target repository] -->|fetch| M[Bare mirror]
    M -->|file:// clone| W[Workspace]
    M -->|file:// fetch of the base branch| D[Orchestrator git directory]
    W -->|mounted at /workspace| S[Sandbox]
    W -->|files only| O[LibGit2WorkspaceGit]
    D --> O
    O -->|CommitChanges| C[One commit in the git directory]
    D -->|force push| R[Remote agent branch]
    R -->|find or create| P[Pull request]
```

### Mirror

The sandbox never reaches GitHub, so the worker first keeps a local copy of the repository and
clones every workspace from it. `RepositoryMirror.Fetch(cloneUrl, repository, ct)` does this and returns the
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
`CreateAsync(request, ct)` takes a `WorkspaceRequest` with the run id, the repository, the clone URL, the base branch,
the `AgentBranch` and the `WorkspaceOrigin`. It updates the mirror and then, for the origin `FromBase`, calls `WorkspaceCloner.Clone`, which gives each run its own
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

When step 2 or 3 throws, `Clone` deletes the folder it just made and rethrows the exception.

`CreateAsync` also creates the orchestrator's git directory, after the clone and still inside the same call, so the
mirror lock of `MirrorLockedWorkspaceStore` covers it. `OwnedGitDirectory.Create` makes the bare repository
`<DataRoot>/gitdirs/<runId>.git` (`StorageLayout.GitDirFor(location)`) with `Repository.Init(path, isBare: true)`. It adds
a temporary remote with the URL `"file://" + mirrorPath`, fetches `+refs/heads/<base>:refs/heads/<base>` from it, removes
the remote again and throws `InvalidOperationException` unless the git directory holds the base commit of the
workspace. Removing the remote also drops the branches it fetched, so `OwnedGitDirectory` records every `refs/heads/*` it
saw before the removal and creates them again afterwards. The git directory therefore keeps the base branch, which
`IWorkspaceGit.MergeBase` reads. It also throws when the git directory already exists. The git directory lies outside the workspace, so the
sandbox never mounts it, and its config is written by the orchestrator only.

`StorageLayout.GitDirFor` and `StorageLayout.ArchiveFor` take a `WorkspaceLocation` and throw
`UntrustedWorkspaceException` unless the full path of the location is a direct child of `<DataRoot>/workspaces/`. A
location edited in the database therefore cannot point a push or an archive at another folder. The folder does not have
to exist, because the push runs from the outbox after the folder is gone. `GitWorkspaceStore.CreateAsync` calls
`StorageLayout.EnsureDataRoot` first. It creates `<DataRoot>` with mode 0700 and sets an existing one to 0700 when group
or others hold any permission bit. The run output store and the run record store call it too, so a data root that
was created without the workspace store still gets mode 0700.

`DeleteWorkspace(workspace)` removes the directory with everything in it, and does nothing when the directory is gone. It leaves
the git directory, which the push still needs. When it throws, `RunFinalizer` keeps the outcome, adds `could not delete
the workspace: <message>` to the errors and calls `Archive` on that workspace, so the leftover directory is archived
like any other archived workspace.

`DeleteGitDirectory(workspace)` deletes the git directory of the workspace and does nothing when it is gone. `RunFinalizer` calls it
for every outcome that has a workspace except `Committed`, after `DeleteWorkspace` or `Archive`. A committed run keeps its git
directory for the push action. `OutboxDispatcher` releases it once the task is delivered, and `TaskPipeline` releases it
when a committed attempt does not reach `delivering`, see [Task pipeline](task-pipeline.md#cleanup). When the finalizer's
call throws, the outcome stays and the run adds `could not delete the git directory: <message>` to its errors.

### Checkouts

`CheckOutAsync(source, commit, run, ct)` creates a folder that holds the files of one commit plus the `.git` of the fresh clone. `source` is
the `Workspace` of an earlier run. The method uses only its `AgentBranch` and the git directory that
`StorageLayout.GitDirFor(source.Location)` names. It never reads the workspace folder of the source, which may be gone
already. Whatever the agent left in that folder and did not commit therefore cannot reach the checkout.

1. `WorkspaceCloner.CloneCommit` clones `"file://" + <git directory>` on the branch of `source` into
   `<DataRoot>/workspaces/<runId>` (`StorageLayout.WorkspaceFor(run)`). It throws `InvalidOperationException` when that
   folder already exists. As in the mirror clone, `file://` makes libgit2 copy the objects, so the checkout shares no
   file with the git directory.
2. The remote `origin` is removed, because its URL is a path on the host.
3. The tip of the branch in the clone must equal `commit`. Otherwise the method deletes the folder it just made and throws
   `InvalidOperationException`, so a commit that is not the tip of the branch is refused and leaves nothing behind.

The result is a `Workspace` with the branch of `source` and `commit` as its `BaseCommit`. The checkout gets no git
directory of its own, so `DeleteGitDirectory` on it does nothing and `DeleteWorkspace` deletes the folder and leaves the git directory of
`source` alone. The clone does not call `OwnedGitDirectory` and does not touch the mirror, so
`MirrorLockedWorkspaceStore` passes `CheckOutAsync` through without the repository lock.

### Continued workspaces

`CreateAsync` with the origin `WorkspaceOrigin.FromWorkspace` makes a workspace that continues from an earlier commit instead of starting
at the base. `FromWorkspace` holds the `Workspace` of the earlier run (`Source`) and the commit (`Commit`). A fix run
uses this to add its own commit on top of the commit that was verified.

1. The mirror is updated as for any run, because the new git directory still fetches the base branch from it.
2. `WorkspaceCloner.CloneCommit` clones the workspace folder from the git directory of `Source`, exactly as for a
   checkout, and removes `origin`. Its tip must equal `Commit`, and the folder is deleted when it does not.
   The branch of the request is checked out. It is created when the clone has no branch of that name, which is the case
   when the new run uses another `AgentBranch` than `Source`.
3. `OwnedGitDirectory.Create` makes the new git directory and fetches `+refs/heads/<base>:refs/heads/<base>` from the
   mirror as before. It then fetches `+refs/heads/<source branch>:refs/heads/<branch of the request>` from
   `"file://" + <git directory of Source>`, removes the temporary remote and throws `InvalidOperationException` unless the
   git directory holds `Commit`. The existence check comes after both fetches, because `Commit` exists
   only in the git directory of `Source`.

The returned `Workspace` has `Commit` as its `BaseCommit`. `CommitChanges` therefore folds the files of the
workspace into a commit whose only parent is `Commit`, whose parent chain reaches the base, and `PushBranchAsync`
pushes all of it. Only the git directory of `Source` has to exist. Its workspace folder may be discarded first. The
git directory of `Source` stays until `DeleteGitDirectory` is called on `Source`.

### Archived workspaces

`Archive(workspace)` is for a workspace that a run archives for the owner. It writes the whole folder to
`<DataRoot>/kept/<runId>.tar` (`StorageLayout.ArchiveFor`) and deletes the folder. `RunFinalizer` calls it for every
workspace it archives, that is after `TimedOut`, `AgentFailed`, `OrchestratorError`, `SecretDetected` and `Cancelled`, and
for a workspace whose delete failed. A tar file runs no code, so the owner can list it with `tar -tf` without a git
command ever reading the agent's `.git`. The archive holds the agent's `.git` as plain files, so extracting it and running
git in the extracted folder would run whatever the agent wrote into `.git/config`. Never do that.

`WorkspaceArchiver.Archive` does the work and returns an `ArchiveResult`, which is `Archived` with the `Archive` path or
`NotArchived` with the `Failure` message. Both cases carry the `Workspace`.

1. The folder must exist, otherwise `Failure` says so.
2. The agent runs as the host user, so it can remove access to its own files. Before it reads anything, the archive code
   gives the owner read, write and execute permission on every directory and read permission on every file. It
   skips symbolic links and never follows one.
3. The tar is written to `<runId>.tar.partial` in the Pax format. The entries are relative to the workspace root, for
   example `README.md` and `.git/HEAD`. A symbolic link becomes a link entry and is never followed. A FIFO or a device
   becomes a header entry without data. The tar writer refuses a Unix socket the agent bound before it writes any byte,
   and an entry refused before its first byte is left out while the archive goes on. The code checks that the position
   of the archive stream did not move. Every other error, including a write that fails in the middle of an entry, ends
   the archive as a failure. The file is then
   moved to `<runId>.tar`, so a crash leaves no half archive under the final name.
4. The folder is deleted.

Two outputs changed with the archive. The record error `could not hide the workspace git directory: <message>` is gone
and `could not archive the workspace: <message>` replaces it, and nothing prints the stderr warning that
named an archived workspace with a `.git` entry any more. The error `could not delete the git directory: <message>` is new.

Any exception in these steps, except an entry that the tar writer refused before writing a byte, is caught and returned
as `Failure`. The folder then stays where it was, and
`RunFinalizer` adds `could not archive the workspace: <message>` to the errors, after the messages that are already
there. `record.json` joins them into its `error` field, see [Run records](run-records.md#errors). When the tar is
written but the delete of the folder fails, `Failure` holds the delete message and the tar stays in `kept/`.

`GitWorkspaceStore.Sweep(keep)` is for the start of a worker, before any task is claimed, so nothing on disk belongs to a
live attempt, see [Worker](worker.md#startup-sweep). It archives every folder under `<DataRoot>/workspaces/` the same way
and deletes every directory under
`<DataRoot>/gitdirs/` whose workspace is not in `keep`. It returns a `SweepReport` with the number of archived
workspaces, the number of deleted git directories and `Failures`, one line for each folder or git directory that could
not be archived or deleted. Each line names the path and the message. Sweep never stops at one failure. A folder that
cannot be archived stays on disk and is not counted as archived.

#### Opening git directories

`OwnedGitDirectory` is the one type that constructs a `Repository` on an orchestrator git directory. It has three
entry points.

| Member | Opens | Used by |
|---|---|---|
| `Create` | the new bare repository, to fetch the base branch into it, and the agent branch of an earlier git directory for a continued workspace | `GitWorkspaceStore.CreateAsync` |
| `OpenWithWorkspace` | the git directory with `RepositoryOptions.WorkingDirectoryPath` set to the workspace and `IndexPath` set to `<git dir>/index` | `CommitChanges` only |
| `OpenBare` | the git directory with no working directory | `FindSecret`, `Compare`, `ReadFile` and `PushBranchAsync` |

No code opens `<workspace>/.git`. The agent can rewrite that directory, with config redirects such as `core.worktree`
and `url.<base>.insteadOf`, hooks, merge state, alternates, a `commondir` file, symbolic links, a gitfile or a nested
repository. All of it stays unread, so none of it can widen a commit or redirect a push. A check against a list of known tricks can
miss one. This design reads nothing from the agent's `.git`, so there is nothing to miss.

The guarantee has three layers, because C# cannot forbid a constructor call inside an assembly that references the
library.

1. The core cannot open a repository. LibGit2Sharp is referenced only by `Cade.Adapters.Local`, so `Cade.Domain`,
   `Cade.Application` and the other adapters cannot name `Repository`. A package reference flows to every project
   that references `Cade.Adapters.Local`, which are `Cade.Worker` and the tests. The Worker can therefore still name
   `Repository`, but no code in it does, and the row of `ProjectRules.All` for the Worker does not allow LibGit2Sharp.
2. The port hands out no repository. Every member of `IWorkspaceGit` takes the domain `Workspace` and returns a domain
   or application value.
3. Inside the adapter, `WorkspaceCommitter`, `CommitSecretScanner`, `CommitComparer` and `BranchPusher` take an `OwnedGitDirectory` and
   never a path or a `Repository`. Only `LibGit2WorkspaceGit` calls `OpenWithWorkspace` and `OpenBare`, and each of its five
   members opens its own and disposes it. `GitWorkspaceStore.CreateAsync` calls `Create` once per run.

What remains is a rule. Nothing opens the agent's `.git`, and only `OwnedGitDirectory` constructs a `Repository` on an
orchestrator git directory. `WorkspaceCloner` reads one too, for a checkout and a continued workspace, but only as the
source of `Repository.Clone`. It constructs a `Repository` on the new clone, and for a
[continued pull request](#continued-pull-requests) also on the mirror, to check the branch and the last pushed commit
before the clone. Five types construct a `Repository` in `Cade.Adapters.Local`.

| Type | Opens |
|---|---|
| `OwnedGitDirectory` | an orchestrator git directory |
| `WorkspaceCloner` | the fresh clone, before the agent runs or a check starts, to remove `origin`, check the commit and create the branch, and the mirror of a continued pull request, to check the branch and the last pushed commit before the clone |
| `RepositoryMirror` | the mirror |
| `GitHarness` | the CADE repository |
| `GitConfigCommitAuthor` | the CADE repository |

`RepositoryConstructionTests` keeps the rule. It reads the compiled IL of `Cade.Adapters.Local` with framework
reflection and fails, naming the type, when any type outside this list calls a `LibGit2Sharp.Repository` constructor.
Because it reads IL, it sees every source form, including `new Repository(...)`, a target-typed `new(...)`, an alias,
a fully qualified name, a lambda and an async method. A lambda or a state machine counts for the type that wrote it.
It cannot see a construction through reflection, and it cannot tell which path one of the five types passes, so "only
on its own path" stays a review rule for those five. The test compares the names as strings. A second test requires the
scan to find `OwnedGitDirectory`, so a scan that sees nothing cannot pass.

### Commit

`LibGit2WorkspaceGit.CommitChanges(workspace, message, author, when)` turns the files of the workspace into one commit in the
orchestrator's git directory and returns its `CommitId`. It runs after the sandbox container is removed
(`SandboxSession` removes it before `RunAsync` ends). `CommitChangesStep` calls `CommitChanges`, `ScanCommitStep` calls
`FindSecret` with the needles from `SecretScanPolicy.NeedlesFor`, and `PushBranchHandler` calls `PushBranchAsync` with
the commit of the action payload. The first two run only after `AgentRunner.RunAsync` has returned, and the push runs
later, when the dispatcher reaches the action.

1. `OwnedGitDirectory.OpenWithWorkspace` opens the git directory with the workspace folder as its working directory and
   `<git dir>/index` as its index. A location outside `<DataRoot>/workspaces/` throws `UntrustedWorkspaceException`, and a
   base commit that is missing from the git directory throws `InvalidOperationException`.
2. `WorkspaceCommitter.CommitAll` replaces the index with the tree of the base commit. This folds every commit the agent
   made and undoes a checkout of another branch, because only the files count.
3. `RetrieveStatus` compares the index with the files. It runs with `StatusShowOption.WorkDirOnly`, untracked files
   included and untracked directories recursed, ignored files excluded and no rename detection. Ignore rules come from
   `.gitignore` files in the workspace. Each reported path is staged with `Index.Add`, or with `Index.Remove` when the file
   is gone. A path is left out when it fits one of three rules.
   - It has a `.git` segment in any letter case, so `.git/config` and `.GIT/x` never enter the index.
   - It is a directory entry, which libgit2 reports for a nested repository.
   - One of its parent folders below the workspace root holds an entry named `.git`. The code only asks whether that
     entry exists and never opens it. A nested repository is left out whole. Files of the base commit inside it stay at their
     base version, because the index started from the base tree and the filter only skips changes.
4. Before the tree is written, `CommitAll` throws `InvalidOperationException` when any index entry has a `.git` segment
   or the gitlink mode. A base commit that already holds a submodule therefore makes every commit of that repository
   fail, and that is deliberate until submodules have a design.
5. A tree is written from the index. When it equals the tree of the base commit, `CommitChanges` returns `null`.
   Otherwise `repo.ObjectDatabase.CreateCommit` makes a commit with the base commit as its only parent and the
   signature `new Signature(author.Name, author.Email, when)` as author and committer, and
   `refs/heads/<workspace.Branch>` in the git directory is set to it. The commit is built from the tree and the parent
   list directly, not with `repo.Commit`, so no repository state can add a parent.

The message is the `TaskTitle` of the task. The author is a `CommitAuthor`, which `RunPreparation` reads through
`ICommitAuthorSource.Read()` (`src/Cade.Application/Ports/ICommitAuthorSource.cs`) before the run starts, and
`CommitChangesStep` takes it from `PreparedRun.Author`.
`GitConfigCommitAuthor` in `src/Cade.Adapters.Local/Harness/` implements it. It discovers the repository that holds the
harness folder with `Repository.Discover`, builds a signature from that repository's effective git config, local first
and then global, and returns only its name and email. It throws `InvalidInputException` with `git user.name and
user.email must be set` when either value is missing, and with `'<path>' is not inside a git repository.` when the
harness folder is not inside one. The time of the commit is the `when` argument of `CommitChanges`, which is
`GetUtcNow()` of the `TimeProvider` that `CommitChangesStep` receives. The sandbox holds no identity, so the one commit
of a run carries the owner's name.

### Secret scan

`LibGit2WorkspaceGit.FindSecret(workspace, commit, needles)` opens the git directory with `OwnedGitDirectory.OpenBare` and
passes it to `CommitSecretScanner.Find`. The steps and the needles are in [Run records](run-records.md#secret-scan). The
scanner compares the base tree with the tree of the commit through `repo.Diff.Compare<TreeChanges>`. It passes
`SimilarityOptions.Renames` explicitly, because rename detection must not depend on any config. A token in the old path
of a renamed file is therefore found. The scan reads only objects of the git directory, so the agent's `.git` plays no
part in it.

### Continued pull requests

`CreateAsync` with the origin `WorkspaceOrigin.FromBranch` makes the workspace of a continuation of an open CADE pull
request, after the owner's `/fix` or for an external review.
`FromBranch` holds the commit CADE pushed last (`LastPushed`), and the branch it starts from is the `AgentBranch` of the
request. A request has exactly one origin, so a workspace has one starting point.

1. The mirror is updated as for any run. It holds `refs/heads/agent/<task>` as GitHub has it now, including commits the
   owner pushed to the branch after CADE's last push.
2. `WorkspaceCloner.ClonePullRequest` opens the mirror and decides before it clones anything. When the mirror has no
   such branch it throws `StateChangedException` with `The branch <branch> does not exist on the remote.` When the branch
   tip does not contain `LastPushed`, or the mirror does not know that commit at all, it throws `StateChangedException`
   with `The branch <branch> no longer holds the last pushed commit <sha>.` Neither refusal leaves a folder or a git
   directory behind, and neither falls back to a workspace at the base branch. A tip that contains `LastPushed` means the
   owner added commits and nobody rewrote the branch.
3. The mirror is cloned on the agent branch through `"file://" + mirrorPath`, origin is removed, and the tip of the clone
   must equal the tip that was checked. The clone keeps the owner's commits.
4. `OwnedGitDirectory.Create` fetches the base branch and then `+refs/heads/<branch>:refs/heads/<branch>`, both from
   the mirror, so the git directory holds the whole history of the branch.

The returned `Workspace` has the branch tip as its `BaseCommit`, so the next commit has the tip as its only parent. A
fast-forward push of that commit cannot lose a commit the owner made before the run started. See
[Push](#push) for the commit the owner makes while the run is going.

`IWorkspaceGit.MergeBase(workspace, baseBranch)` is the commit where the agent branch left the base branch. The ladder
and the reviewer compare against it, and so does the pull request body, because it is the diff GitHub shows the owner. The
size limit and the integrity rules are the exception. They count from the branch tip at the start of the attempt
(`Attempt.StartCommit`), so the owner's commits do not count against the agent. The `Base commit` row of the body shows the
merge base on a continuation, like `What changed`.
`CommitComparer.MergeBase` reads `refs/heads/<agent branch>` and `refs/heads/<base>` of the orchestrator git directory
and uses `ObjectDatabase.FindMergeBase`. It throws `StateChangedException` with `The branch <branch> has no merge
base with <base>.` when the histories are unrelated, and `StateChangedException` when either branch is missing from the
git directory. After the owner merged the base branch into the pull request
branch, the merge base is the base branch commit that was merged. `IWorkspaceGit.IsAncestor(workspace, ancestor,
descendant)` answers whether one commit lies in the history of another. The verifying stage uses it to check that the
commit under test still holds `LastPushed`.

### Change sets

`LibGit2WorkspaceGit.Compare(workspace, from, to)` returns the changes between two commits as a `ChangeSet`, and
`ReadFile(workspace, commit, path)` returns one file of a commit. Both open the git directory with
`OwnedGitDirectory.OpenBare` and hand it to `CommitComparer`, so only objects of the git directory are read. The agent's
`.git` plays no part. The commits are not tied to `workspace.BaseCommit`, so a caller can compare any two commits that the
git directory holds, such as the base and the tip of a continued workspace, which spans every commit between them.

`CommitDiff` is the helper that `CommitSecretScanner` and `CommitComparer` share. `Lookup` finds a commit and throws
`InvalidOperationException` with `<label> '<sha>' is missing from the git directory.` when it is absent. `Compare` diffs
two trees with `SimilarityOptions.Renames` passed explicitly, so rename detection never depends on a config.

1. `CommitComparer.Compare` looks up both commits, so a missing one throws `InvalidOperationException`.
2. It diffs the two trees as a `Patch`. Each entry becomes a `FileChange` with the new `Path`, the `ChangeKind`, and a
   `Rename` holding the `OldPath` for a rename and `null` otherwise. `FileChange` throws `ArgumentException` when the
   `Rename` and the kind disagree. The domain `ChangeKind` has four values. A type change reads as
   `Modified` and a copy as `Added`. The file is aliased in `CommitComparer`, because `LibGit2Sharp.ChangeKind` has the
   same name.
3. `Patch` is the unified diff of that one file, as libgit2 wrote it and uncut. `AddedLines` and `RemovedLines` are the
   lines that start with `+` and `-` after the first `@@` line, without that character and without the line break.
   A binary file has `IsBinary` set, empty lists and a patch without hunks.
4. `ChangeSet.Files` is in ordinal path order.

`CommitComparer.ReadFile` looks up the commit, reads the entry at `path` and returns one case of `FileAtCommit` in
`src/Cade.Application/Verification/Changes/FileAtCommit.cs`. A regular file is an entry whose mode is `NonExecutableFile` or
`ExecutableFile`.

| Case | When |
|---|---|
| `Text(Content)` | a regular file that git does not count as binary. `Content` is the blob decoded as UTF-8 |
| `Binary` | a regular file whose blob git counts as binary |
| `NotRegular` | a folder, a symbolic link or a submodule sits at `path`, or a file, a link or a submodule sits where one of its folders should be |
| `Missing` | nothing sits at `path`, and every folder on the way is a folder or absent |

A symbolic link is stored as a blob that holds its target path, so reading it would return the path of the target as if
it were the content of the file. LibGit2Sharp's `Tree[path]` answers `null` both when nothing sits at the path and when
something other than a folder sits where one of its folders should be. On `null`, `ReadFile` therefore walks the folders
of the path from the root. An absent folder gives `Missing`, and an entry that is not a folder gives `NotRegular`.
`ReadFile` throws for none of these cases, so the caller decides what a file that is not text means.

### Push

`LibGit2WorkspaceGit.PushBranchAsync(workspace, commit, target, mode, ct)` publishes the agent branch from the
orchestrator's git directory. `RemoteTarget` holds a `RemoteUrl` and optional `RemoteCredentials`, a user name and a `Secret`. The
`ToString` of the credentials shows the key name and never the value. `PushBranchHandler` gets the target from
`IRepositoryHost.PushTarget` and the commit and the `PushMode` from the payload of the action. `BranchPusher.Push(owned, workspace, commit, target, mode, ct)`
does the work.

1. `OwnedGitDirectory.OpenBare(workspace)` opens the git directory only. The workspace folder does not have to exist,
   which lets the push run later, after `DeleteWorkspace`.
2. `refs/heads/<branch>` in the git directory must point at `commit`. Otherwise the method throws
   `StateChangedException` and nothing leaves the host. The branch is an `AgentBranch`, so the type guarantees that
   it is `agent/` followed by a valid task id, and a refspec cannot be injected through it.
3. The remote `origin` is set to the URL of the target on every push. An entry from an earlier push is removed first,
   and the entry is removed again in a `finally` block. The URL therefore never comes from a config file. With
   `PushMode.Force` the refspec `+refs/heads/<branch>:refs/heads/<branch>` is pushed with the leading `+`, so the push is forced. Forcing is safe
   because the branch belongs to the agent, and a rerun of a task replaces its earlier commit. The credentials handler
   returns the user name and the value of the password. Without credentials there is no handler, which is enough for a
   local remote. With `PushMode.FastForward` the refspec has no `+`. Before the push the pusher reads the tip of the
   branch from the refs the remote advertises, without a fetch, so the git directory does not change. A remote without
   the branch takes the push. A tip that the git directory does not hold, or that `CommitComparer.IsAncestor` does not find
   in the history of `commit`, throws `PushRejectedException` with `<branch> is not a fast-forward of <tip>`, with the full
   sha of the tip, and nothing is pushed. The git directory holds the whole history of `commit`, so a tip it does not hold
   is not in that history. A tip that moves between the check and the push is still refused, because the refspec has no
   `+`. Only a continued pull request pushes this way, because its branch holds the owner's commits and a
   forced push would delete the ones that arrived after the run started.
4. libgit2 reports a ref the remote refused only through `PushOptions.OnPushStatusError`, and `Push` itself returns
   normally. The pusher pushes one refspec, so at most one reference is refused. It keeps that reference with its message
   and throws `PushRejectedException` with `The remote rejected the push (<reference>: <message>).` after the push, in
   either mode. A `NonFastForwardException` of LibGit2Sharp becomes `PushRejectedException` with the same text, where the
   reference is `refs/heads/<branch>` and the message is that of the exception.

`PushBranchAsync` runs the synchronous push and returns a completed task. The push stops when the token is cancelled,
see [Cancellation](#cancellation). Pushing the same commit twice from the same git directory succeeds and leaves the
remote branch at that commit, so a push that ran again after a crash does no harm.

The push never goes through a repository the agent can write. The agent's `.git/config` could hold a
`url.<base>.insteadOf` entry that would redirect the push, and the GitHub token with it, to another host. The git
directory has a config that only the orchestrator wrote, so nothing from the workspace plays a part in the push.
LibGit2Sharp runs no git hooks, filter drivers or `core.fsmonitor`, so the worker never starts the `git` CLI on a
workspace.

`AgentBranch` in `src/Cade.Domain/Repositories/AgentBranch.cs` is the one source of the `agent/` prefix.
`AgentBranch.For(task)` builds the branch name `agent/<taskId>` and `AgentBranch.Prefix` is `agent/`. `Run` holds that
branch, `CreateWorkspaceStep` puts it in the `WorkspaceRequest`, and `WorkspaceCloner.Clone` creates it in the
workspace.

### Repository host

`IRepositoryHost` in `src/Cade.Application/Ports/Repositories/IRepositoryHost.cs` is the port for what is specific to
the host of the repository, apart from the reads of [Items of a repository](#items-of-a-repository).
`GitHubRepositoryHost` in `src/Cade.Adapters.GitHub/` implements it. It reads
`GitHubOptions` through `IOptions<GitHubOptions>`. It answers `CloneUrl` and `PushTarget` itself and hands every other
call to the part that owns the resource, which is `GitHubPullRequests`, `GitHubIssues`, `GitHubIssueComments` or
`GitHubIdentities`. `GitHubClients` builds the Octokit client of each call.

| Member | What it does |
|---|---|
| `CloneUrl(repository)` | formats `GitHubOptions.CloneUrlTemplate` with `CultureInfo.InvariantCulture`, where `{0}` is `<owner>/<name>`, and returns a `RemoteUrl`. `CreateWorkspaceStep` puts it in the `WorkspaceRequest`, so the mirror fetches from it |
| `PushTarget(repository, secrets)` | returns a `RemoteTarget` with the clone URL and a `RemoteCredentials`. The user name is the repository owner and the password is `secrets.Get(GitHubSecretKeys.Token)` |
| `FindOpenPullRequestAsync(repository, head, baseBranch, secrets, ct)` | returns the open pull request from the head, into `baseBranch` when one is given, as an `ExistingPullRequest`, or `null`. `PullRequestPublisher` passes the head and the base of the draft, and `IssueTargetResolver` passes no base |
| `CreatePullRequestAsync(draft, secrets, ct)` | creates the pull request and returns its `PullRequestRef` |
| `UpdatePullRequestBodyAsync(repository, number, body, secrets, ct)` | replaces the body of the pull request |
| `PullRequestSnapshotAsync(repository, number, secrets, ct)` | reads the pull request by its number and returns a `PullRequestSnapshot`, see below |

`PullRequestDraft` in `src/Cade.Domain/Repositories/PullRequests/` carries the `RepositoryId`, the head `AgentBranch`, the base
`BranchName`, the `TaskTitle` and the body. `PullRequestRef` is the number and the URL of a pull request, and
`ExistingPullRequest` is a `PullRequestRef` with the body that GitHub holds. The host reads the token from the `SecretSet`
at each call. The text of a `RemoteTarget` shows the secret as `CADE_GITHUB_TOKEN(***)`.

### Pull request body

`PullRequestBody.Build(task, issue, changes, identity, provenance, agent, notes)` in
`src/Cade.Application/Delivery/PullRequests/PullRequestBody.cs` builds the body. `DeliveryActions.For` passes
`attempt.Task.Issue` and `attempt.Changes`. The headings are those of `harness/templates/pull_request_template.md`. The
method takes no `RunResult`, so `DeliveryActions` can build the body before the pull request exists. The layout changed
with this contract. Earlier bodies started with the task text and a line `---`.

1. For an issue task, the line `Closes #<issue>` and a blank line.
2. `## Task`, the line `Kind: <kind>.` and then the text. A file task shows its task file, trimmed. An issue task shows
   the line `The task is issue #<issue>, with the answers and hints in its comments.` and nothing of the issue. A copy
   would put text that CADE did not write into the body raw, and a closing keyword such as `Closes #7` inside it would
   close another issue when the pull request is merged.
3. `## What changed`, then one line for each file of the change set inside `CommentText.Fenced`, written as
   `<A, M, D or R> <path> (+<added> -<removed>)`. A rename adds ` from <old path>` and a binary file shows `(binary)`
   instead of the counts. Every control character in a path, a carriage return or a line feed included, becomes a space,
   so a path is always one line. Without a change set the section says `Not recorded.`.
4. `## Evidence`, then the table of [Run records](run-records.md#pull-request-body), whose first row is `Kind`.

The closing keyword closes the issue when the pull request is merged into the default branch of the repository, and
only then. A pull request against another base branch leaves the issue open.

Text that CADE did not write cannot reach GitHub raw. Paths come from the agent, so they sit in a fence that is longer
than any run of backticks in the list, and a path cannot mention a user, link or load an image. The rung summaries of
the ladder can hold such paths too, and a table cell cannot hold a fence. A `StageNote` is quoted by default. The body
writes its result as a code span through `CommentText.InlineCode`, after each `|` became `¦` (U+00A6) and every control
character, a line break included, became a space. The pipe is replaced and not escaped, because GitHub splits a row on
every unescaped `|` and a backslash in the text could pair with an added backslash and leave the pipe live. Only a note
built through `StageNote.Trusted` is written as plain text, with `|` escaped as `\|`. `LadderNotes.For` builds the
review note and the fix round note that way, `GatedStage` builds the `Policy gate` note that way, and the rung notes are
built with the constructor, so they are quoted. The factory, the flag and the setter of `Result` are `internal`, so code
outside `Cade.Application` can neither call `Trusted` nor carry the flag to new text with a `with` expression.

GitHub refuses a body over 65 536 characters, so the body is kept within `CommentText.MaxBytes` (60 000 bytes). The
list of files has no cap of its own, because ignored paths such as lock files do not count toward the size limit, and a
file task text has none either. The method bounds every part in this order.

1. Every cell of the table is cut to 1 024 bytes, and a cut cell ends with ` [cut at <n> bytes]`, where `<n>` is the
   budget it was cut to. The cut happens after the `|` is escaped or replaced, and a quoted cell is cut so that its code
   span, with its backtick fences, stays within the same size. Such a cell is cut to 1 024 bytes less its fences and
   their padding, and names that budget, such as `1022` for one backtick on each side. The table has 11 rows for the
   fields and at most 8 for the notes, which are the five rungs, the review, the fix rounds and the policy gate, and a
   row is at most about 2 100 bytes, so the table has a fixed maximum of about 40 000 bytes.
2. The method measures the fixed parts, which are the headings, the table and the room that the list needs for a fence
   of three backticks around the line `and <n> more files`. What is left is the room of the task text.
3. The task text is shown whole or not at all, and the method never cuts the text of the owner. A file task text, trimmed,
   that fits the room goes under `## Task` byte for byte, also when it is exactly as long as the room. A longer text is
   replaced by the line `The task text is <n> bytes, too long to show here. It is in the task file.`, where `<n>` is
   the size of the trimmed text in UTF-8 bytes, and no part of the text is shown.
4. The list gets what is left after step 3. It keeps whole lines while the list stays within that budget, and the last
   line inside the fence is `and <n> more files`. The list is sized with the fence that its own lines need, so a list
   that is cut never takes more room than the reserve of step 2 plus the lines that fit.

The parts of steps 1 and 2 are bounded and stay below the limit, and the line of step 3 is short, so step 4 always has
room, and the body is within 60 000 bytes for any task text, any change set and any note.

Each pull request call builds a new Octokit `GitHubClient` with the `cade` product header, the base address
`GitHubOptions.ApiBaseUrl` and the token as credentials. Each awaits Octokit through `WaitAsync(ct)` inside
`GitHubCalls.Guard`, see [Failures of GitHub](#failures-of-github).

1. `FindOpenPullRequestAsync` lists open pull requests with `PullRequest.GetAllForRepository(owner, name, request)`.
   The request filters on state `Open`, on the head `<owner>:<head>` and, when `baseBranch` is given, on the base branch.
   It returns the number, the `HtmlUrl` and the body of the first one, with a missing body as an empty text, or `null`
   when the list is empty.
2. `CreatePullRequestAsync` calls `PullRequest.Create(owner, name, new NewPullRequest(title, head, base) { Body = body })`
   and returns the number and the `HtmlUrl` of the new pull request.
3. `UpdatePullRequestBodyAsync` calls `PullRequest.Update(owner, name, number, new PullRequestUpdate { Body = body })`.
4. `PullRequestSnapshotAsync` calls `PullRequest.Get(owner, name, number)`. It returns `PullRequestState.Merged` with
   `MergedAt` when GitHub reports the pull request as merged, `Closed` with `ClosedAt` when its state is closed without
   a merge, and `Open` with no time otherwise. The head is the commit id of `Head.Sha`. `PullRequestSnapshot.Labels` holds the
   names of `PullRequest.Labels`, the empty list when GitHub sends none. The merge observer calls it, see
   [Worker](worker.md#merge-observer).

`PullRequestPublisher` in `src/Cade.Application/Delivery/PullRequests/PullRequestPublisher.cs` decides which of the
calls to make. Both `OpenAsync` and `UpdateAsync` find the open pull request first. `OpenAsync` creates one only when
there is none, and both update the body only when the found body differs from the body of the draft. A rerun of a task
therefore stays on the same pull request and shows the new body, because the force push already updated its branch.
`UpdateAsync` serves a continuation and never creates one. When it finds none, it throws `StateChangedException` with
`pull request #<n> is no longer open, CADE did not open a new one`. `OpenPullRequestHandler` calls the publisher, see
[Outbox](outbox.md#handlers). The token is the owner's fine-grained token.

`PushBranchHandler` calls `PushBranchAsync` for a push action of the outbox, with the workspace and the commit stored in
the payload, see [Outbox](outbox.md#handlers). `TaskPipeline` writes the push action, the pull request action and the
three gate actions in the transition of the task to `delivering`, see [Task pipeline](task-pipeline.md#delivery-actions).

### Delivery labels and the gate comment

The three actions after the pull request carry the verdict of the policy gate, see [Trust ladder](trust-ladder.md). Each
has the purpose `gate` and targets the pull request through its head branch, so `IssueTargetResolver` finds the number
once the pull request is open. The dispatcher runs them after the pull request, in `seq` order.

| `seq` | Type | What it does |
|---|---|---|
| 3 | `add_labels` | adds `agent:routine` or `agent:needs-decision`, and `agent:awaiting-owner` |
| 4 | `remove_labels` | removes the other of `agent:routine` and `agent:needs-decision`, so a rerun on the same pull request leaves one of them |
| 5 | `post_comment` | posts `GateComment.For(gate, proposal)` |

`GateComment` names the category, lists the fired rules and states the reviewer's proposal. Every path, pattern and
integrity entry stands inside one fenced block, see [Trust ladder](trust-ladder.md#gate-comment). The labels are
among those that `AgentLabels.Writable` allows. A comment that holds a secret, or one the handler refuses for another reason,
fails the action at once, and the task ends in `needs_human` with the pull request still open, see
[Outbox](outbox.md#retries-and-failure).

### Issues, comments and labels

Fourteen more members of `IRepositoryHost` read and write issues, comments and reviews. The records are in `src/Cade.Domain/Issues/`.
`HostUser` is the numeric user id and the login. `IssueSnapshot` is the number, the title, the body, the `IssueState`
(`Open` or `Closed`), the author, the label names and `IsPullRequest`. `IssueCommentSnapshot` is the comment id, the author,
the body and the creation time. `ReviewSnapshot` is the id, the author, the body, the `ReviewState` (`Approved`,
`ChangesRequested`, `Commented`, `Dismissed` or `Pending`) and the submit time of a pull request review, and
`ReviewCommentSnapshot` is the id, the author, the body, the file path and the creation time of a comment on a line of the
diff. `IssueDraft` is the title, the body and the label names of an issue to create. A missing
body is an empty text. No Octokit type crosses the port.

Each member builds its client as the pull request members do. Every list reads every page with `ApiOptions.PageSize`
100.

| Member | Octokit call | What it returns |
|---|---|---|
| `IdentityAsync(secrets, ct)` | `User.Current()` | the `HostUser` that the token acts as. The adapter reads it once per token, or again when two first reads run at the same time, and keeps it for the lifetime of the adapter |
| `ListOpenIssuesAsync(repository, label, creator, secrets, ct)` | `Issue.GetAllForRepository(owner, name, request, options)` with state `Open`, the label, `Creator` set to the login of `creator`, sorted by creation time ascending | the issues, with `IsPullRequest` true for an item that holds a `pull_request` object, because the issues API also returns pull requests |
| `ListOpenIssuesAsync(repository, secrets, ct)` | the same call with state `Open` and the same order, without a label and a creator | the open issues of every account with any label, pull requests marked as above. An issue whose account no longer exists has no user in the answer and is left out |
| `FindIssueAsync(repository, number, secrets, ct)` | `Issue.Get(owner, name, number)` | the issue, or `null` when GitHub answers 404 or 410 |
| `ListCommentsAsync(repository, number, since, secrets, ct)` | `Issue.Comment.GetAllForIssue(owner, name, number, request, options)` with `Since` set | the comments ordered by creation time. `Since` filters on the update time, so an edited old comment comes back and the caller reads the creation time |
| `ListReviewsAsync(repository, number, secrets, ct)` | `PullRequest.Review.GetAll(owner, name, number, options)` | every review of the pull request ordered by submit time. A review whose account no longer exists has no user in the answer and is left out |
| `ListReviewCommentsAsync(repository, number, since, secrets, ct)` | `PullRequest.ReviewComment.GetAll(owner, name, number, options)` | the review comments created at or after `since`, ordered by creation time. Octokit takes no time on this call, so the adapter reads every page and filters. A comment whose account no longer exists is left out |
| `FindCommentAsync(repository, number, marker, secrets, ct)` | `Issue.Comment.GetAllForIssue(owner, name, number, options)` | the id of the first comment of the token's own user whose body contains the marker, or `null`. The user id is the `Id` of `IdentityAsync`, so a comment of another user with the marker never counts |
| `FindIssueByMarkerAsync(repository, marker, secrets, ct)` | `Issue.GetAllForRepository(owner, name, request, options)` with state `All`, `Creator` set to the login of `IdentityAsync`, sorted by creation time ascending, without a label | the number of the first issue of the token's own user whose body contains the marker, or `null`. The user is compared by id, as for a comment, and a pull request never counts |
| `CreateCommentAsync(repository, number, body, secrets, ct)` | `Issue.Comment.Create(owner, name, number, body)` | the id of the new comment |
| `CreateIssueAsync(repository, draft, secrets, ct)` | `Issue.Create(owner, name, issue)` with a `NewIssue` of the title, the body and every label of the draft | the `IssueNumber` of the new issue. Only `CreateIssueHandler` calls it, see [Outbox](outbox.md#handlers) |
| `CloseIssueAsync(repository, number, secrets, ct)` | `Issue.Get(owner, name, number)`, then `Issue.Update(owner, name, number, update)` with the state `Closed` and the milestone the issue has | nothing. Octokit sends a missing milestone as `null`, which would remove it from the issue. Only `CloseIssueHandler` and `CloseIssueSilentlyHandler` call it |
| `AddLabelsAsync(repository, number, labels, secrets, ct)` | `Issue.Labels.AddToIssue(owner, name, number, names)` with the `Value` of each `WritableLabel` | nothing. All names go in one request |
| `RemoveLabelsAsync(repository, number, labels, secrets, ct)` | `Issue.Labels.RemoveFromIssue(owner, name, number, name)` once for each `WritableLabel`, in order | nothing |

Of these members only two map a 404, and `FindIssueAsync` also maps a 410, which GitHub answers for a deleted issue and for which Octokit has no exception type of its own. `FindIssueAsync` returns `null` for both, and `RemoveLabelsAsync` treats a 404 as success,
because a label that is not on the issue is already removed. Every other failure becomes a CADE exception, see
[Failures of GitHub](#failures-of-github).

The filter on the creator is a request parameter, and the caller still compares the author of each issue. Logins can be
renamed and taken by another person, so code that decides who owns an issue or a comment compares `HostUser.Id` and never
the login. Octokit 14 gives an `Issue` no author association and an `IssueComment` no issue number, so the snapshots carry
neither.

### Items of a repository

`IItemHost` in `src/Cade.Application/Ports/Repositories/IItemHost.cs` is the port that reads the issues and pull requests
of a repository, which CADE calls items, and the checks and labels beside them. It also merges and closes a pull request
and changes the labels of an item. Its records and enums are in `src/Cade.Domain/Repositories/Items/`.

`RepositoryItemSnapshot` is the number, the `RepositoryItemKind`, the `RepositoryItemState`, the title, the body, the
author as a `HostUser`, the label names, the times of creation, of the last change and of the close, and `PullRequest`,
which is a `PullRequestDetail` or null. `PullRequestDetail` is the head commit, the head branch, the base branch and
whether the pull request is a draft. Both branches are texts and not `BranchName`, so a name that the host sends is taken
as it is. `RepositoryItemId` is the `RepositoryId` and the `IssueNumber` of one item. `RepositoryItemKindNames` names the
kinds `issue` and `pull_request`, `RepositoryItemStateNames` names the states `open`, `closed` and `merged`, and
`CommitChecksStatusNames` names the statuses `none`, `running`, `passed` and `failed`.

`OwnerLabel` in `src/Cade.Application/Outbox/Labels/OwnerLabel.cs` is a label that the owner may add to an item or remove
from it. It has 1 to 50 characters (`MaxLength`), no control character, no line break and no space at either end. It is
none of the six labels of `AgentLabels`, compared without regard to case. It is neither `.` nor `..`, because .NET takes
such a name for a step in the address of a removal and cuts it out, and the request would then name another address than
that label. `Parse` throws `InvalidInputException` with `Label '<value>' is invalid, <rule>.`, and `TryParse` gives the
rule.

The contract of the eleven members is this.

- `ListOpenItemsAsync(repository, secrets, ct)` gives the open issues and pull requests together.
- `ListChangedItemsAsync(repository, since, secrets, ct)` gives every item that changed at or after `since`, open or not.
- A pull request from either of these two lists comes without its detail.
- `ListOpenPullRequestsAsync(repository, secrets, ct)` gives the open pull requests.
- `FindItemAsync(item, secrets, ct)` gives one item, open or not.
- `FindItemAsync` gives null when the host has no such item.
- `FindItemAsync` gives null when the host moved the item to another repository.
- A renamed repository does not make `FindItemAsync` give null.
- Only `ListOpenPullRequestsAsync` and `FindItemAsync` give a pull request its detail.
- `PullRequest` of the snapshot of an issue is always null.
- `ChecksOfAsync(repository, commit, secrets, ct)` gives the checks of the commit as one `CommitChecksStatus`.
- The status `None` means that no check ran on the commit.
- `ChecksOfAsync` throws `UnavailableException` when the checks cannot all be read.
- `ListLabelsAsync(repository, secrets, ct)` gives the names of the labels of the repository.
- `MergePullRequestAsync(item, head, secrets, ct)` merges the pull request with a merge commit.
- It merges only while the head of the pull request is `head`.
- A merge that the state of the pull request does not allow, or that the host does not carry out, throws
  `StateChangedException` with the words of the host.
- `ClosePullRequestAsync(item, secrets, ct)` closes the pull request without a merge.
- `AddOwnerLabelsAsync(item, labels, secrets, ct)` adds the labels to the item and keeps the ones it has.
- `RemoveOwnerLabelsAsync(item, labels, secrets, ct)` removes the labels from the item and keeps the others.
- A label that the item does not have counts as removed.
- `RemoveOwnerLabelsAsync` throws `StateChangedException` when a removed name is still on the item.
- `AddStartLabelAsync(item, secrets, ct)` adds the label `agent` to the item.
- `AddStartLabelAsync` is the one way the label `agent` reaches an issue that exists.

`GitHubItemHost` in `src/Cade.Adapters.GitHub/Items/` implements the port, and `AddGitHubDelivery` registers it. It builds
its own `GitHubClients` and hands each call to a part. `GitHubItemLists` holds the three lists, the single read and the
labels. `GitHubItemAddress` checks that the answer of the single read is the item that was asked for.
`GitHubCommitChecks` holds the checks. `GitHubItemWrites` merges, closes and labels. `GitHubItemSnapshots` maps an `Issue`
or a `PullRequest` of Octokit to a snapshot.

| Member | Octokit call |
|---|---|
| `ListOpenItemsAsync` | `Issue.GetAllForRepository(owner, name, request, options)` with state `Open`, sorted by creation time ascending, without a label and a creator |
| `ListChangedItemsAsync` | the same call with state `All` and `Since` set to `since` |
| `ListOpenPullRequestsAsync` | `PullRequest.GetAllForRepository(owner, name, request, options)` with state `Open` |
| `FindItemAsync` | `Issue.Get(owner, name, number)`, then `Repository.Get(owner, name)` when the answer names another repository, then `PullRequest.Get(owner, name, number)` when the issue is a pull request |
| `ListLabelsAsync` | `Issue.Labels.GetAllForRepository(owner, name, options)` |
| `MergePullRequestAsync` | `PullRequest.Merge(owner, name, number, request)` with `Sha` set to `head` and the merge method `Merge` |
| `ClosePullRequestAsync` | `PullRequest.Update(owner, name, number, changes)` with state `Closed` |
| `AddOwnerLabelsAsync` | `Issue.Labels.AddToIssue(owner, name, number, names)`, once for each label with that one name |
| `RemoveOwnerLabelsAsync` | `Issue.Labels.RemoveFromIssue(owner, name, number, name)` once for each label, then `Issue.Get(owner, name, number)` |
| `AddStartLabelAsync` | `Issue.Labels.AddToIssue(owner, name, number, names)` with `AgentLabels.Start` alone |

Every list reads every page with `ApiOptions.PageSize` 100. The snapshots follow these rules.

- An issue with a `pull_request` object is a pull request.
- The state is `Merged` when GitHub sent a merge time, `Open` when its state word is `open`, and `Closed` otherwise.
- A missing author is the `HostUser` with the id 0 and the login `ghost`, so an item of a deleted account stays in a list.
- A missing title, text or branch name is an empty text.
- The time of the last change is the time of creation when GitHub sent no time of change.
- A pull request whose head commit `CommitId.TryParse` refuses comes without its detail.

For a pull request `FindItemAsync` builds the snapshot from the answer of `PullRequest.Get` alone. A 404 or a 410 to
any of its reads gives null.

GitHub answers the read of a transferred issue with 301, Octokit follows it, and the answer is an issue of another
repository. A write to that number would be redirected too. So `GitHubItemAddress` reads the repository and the number
from the `Url` of the issue and compares the repository without regard to case. Another number means that the item is
gone. When only the repository differs, the repository may have been renamed. The adapter then reads the repository by
the asked name, which GitHub redirects after a rename too. The item is the asked one when the `FullName` of that answer is
the repository of the `Url`. A `Url` that cannot be read counts as gone.

#### The checks of a commit

`GitHubCommitChecks` asks for the check runs of the commit with
`Check.Run.GetAllForReference(owner, name, commit, new CheckRunRequest(), options)` in pages of 100, and for its combined
status with `Repository.Status.GetCombined(owner, name, commit)`. Octokit follows the link to each next page and joins
the runs. Every word of GitHub is read through `StringValue`, so a word that Octokit does not know throws nothing. The
first row that holds decides.

| What GitHub said | Result |
|---|---|
| A call was refused, or fewer runs came back than their count says | `UnavailableException` |
| A run is `completed` with a conclusion other than `success`, `neutral` or `skipped`, or the combined state is `failure` or `error` | `Failed` |
| A run has a status other than `completed`, or the combined state is `pending` with a count above 0 | `Running` |
| No run came back and the count of the statuses is 0 | `None` |
| Anything else | `Passed` |

A conclusion that GitHub adds later is no `success`, so it reads as failed. A status that it adds later is no
`completed`, so it reads as running. GitHub answers the combined state `pending` with a count of 0 for a commit without a
status, which is why the count is read beside the state.

A refusal of either call reaches the caller as `UnavailableException` with the message of the
[guard](#failures-of-github), also for a 404. A `TransientException` passes unchanged.

#### Writing to an item

GitHub answers 405 to a merge that it cannot carry out and 409 when `head` is not the head of the pull request. The
[guard](#failures-of-github) turns both into `StateChangedException`. An answer whose `Merged` is false throws
`StateChangedException` with the message of the answer.

A merge from the outbox checks more than GitHub does. `MergePullRequestHandler` merges only an open pull request that the
account of the token opened and that is no draft. Its head and base branch must be those of the payload, CADE must not
hold its task, and the checks of the commit must have passed or not exist. The head of the payload is sent as `Sha`, so
GitHub refuses the merge when a commit arrived in the meantime. The call names no base branch, so only the handler
compares it, before the call. The order of the checks and their refusals are under [Outbox](outbox.md#handlers).

So a merge can come from the outbox, after a click of the owner in the panel, as well as from GitHub itself.
`MergeObserver` records a merge from the outbox as it records a merge on GitHub, because it reads the open pull request of
a task from GitHub either way, see [Worker](worker.md#merge-observer).

No call replaces the labels of an item as a set. Octokit does not escape a label name in the address of a removal, so
`GitHubItemWrites` passes `Uri.EscapeDataString` of the name. A 404 to one removal counts as removed. After the last
removal the adapter reads the item once and compares the removed names with its labels without regard to case.

### Failures of GitHub

`GitHubCalls.Guard` in `src/Cade.Adapters.GitHub/GitHubCalls.cs` runs every Octokit call of the parts of
`GitHubRepositoryHost` and of `GitHubItemHost`, so no Octokit type crosses a port. It turns a failure into one category of the
[error model](conventions.md#the-error-model) and keeps the Octokit exception as the inner exception. The subject of
the message is `<owner>/<name>#<number>` for a call
about one issue or pull request, `<owner>/<name>` for a list, a create or the checks of a commit, and `the user of the token` for `IdentityAsync`.

| Failure | Category | Message |
|---|---|---|
| `RateLimitExceededException`, `SecondaryRateLimitExceededException`, `AbuseException` or a 429 | `TransientException` | `GitHub limited the rate of calls for <subject>.` |
| An `ApiException` with a status of 500 or more | `TransientException` | `GitHub answered <status> for <subject>.` |
| `HttpRequestException` | `TransientException` | `GitHub could not be reached for <subject>: <message>` |
| `TaskCanceledException` while the token of the caller is not cancelled, which is a timeout of the HTTP client | `TransientException` | `The GitHub call for <subject> timed out.` |
| 401 or 403 | `UnavailableException` | `GitHub refused the token with <status> for <subject>. Check the token and its permissions.` |
| 404 or 410 | `StateChangedException` | `GitHub answered <status> for <subject>, which does not exist or is gone.` |
| Any other `ApiException` | `StateChangedException` | `GitHub refused the call for <subject> with <status>: <message of GitHub>` |

A cancel of the caller passes unchanged. `FindIssueAsync` and `FindItemAsync` pass `missing: null` to the lookup form of
the guard, which returns that value for a 404 or a 410. `RemoveLabelsAsync` and `RemoveOwnerLabelsAsync` catch the 404
inside each guarded call, so a 410 there stays a `StateChangedException`. The task pipeline requeues a `TransientException` and sends the other two categories to
`needs_human`, and the outbox dispatcher retries a `TransientException` and fails the other two at once, see
[Outbox](outbox.md#retries-and-failure). The merge observer and the intake log the message of the guard.

### Failures of git

`GitCall.Run` in `src/Cade.Adapters.Local/WorkspaceGit/GitCall.cs` runs every member of `LibGit2WorkspaceGit` and the
work of `GitWorkspaceStore.CreateAsync` and `CheckOutAsync`, so every LibGit2Sharp call of the `WorkspaceGit` and
`Workspaces` folders runs inside it.

| Failure | Result |
|---|---|
| `UserCancelledException` while the token is cancelled | the `OperationCanceledException` of the token, see [Cancellation](#cancellation) |
| The `NotFoundException` of LibGit2Sharp, for a branch, a commit or an object that git cannot find | `StateChangedException` with `Git cannot find a branch, commit or object: <message>` |
| Any other LibGit2Sharp exception | passes unchanged |

The adapter throws `StateChangedException` itself for the facts it checks. They are a branch that is not at the commit
to push, a missing branch or no merge base in `MergeBase`, and the two refusals of a continued pull request. A
`PushMode.FastForward` push that would not be a fast-forward throws `PushRejectedException`, a `StateChangedException`,
before it pushes.
`CreateWorkspaceStep` turns a `StateChangedException` from the workspace of a continued pull request into
the run outcome `BranchMoved`. A push that the remote rejects stays a `PushRejectedException`.

## Cancellation

The cancellation token reaches the three network transfers of git. `GitWorkspaceStore.CreateAsync` checks it
before the mirror fetch and before the clone, and `BranchPusher.Push` checks it before it opens anything. `ListReferences`
takes no token, so the ref listing of a `PushMode.FastForward` push cannot be aborted. The pusher checks the token again
after the listing and the ancestry check, before the push. During a transfer, `RepositoryMirror`, `WorkspaceCloner` and
`BranchPusher` set `OnTransferProgress` on the
fetch options, and the pusher also sets `OnPushTransferProgress`. Each handler returns `false` once the token is
cancelled, which tells libgit2 to abort the transfer. LibGit2Sharp reports that abort as `UserCancelledException`, and
`GitCall.Run` turns it into `OperationCanceledException` when the token is cancelled, see
[Failures of git](#failures-of-git). The mirror fetch and the clone
belong to a run, and `RunService` ends such a run with `Cancelled`. The push belongs to an outbox action, and a cancelled
dispatcher leaves that action pending, see [Outbox](outbox.md#retries-and-failure). The commit, the secret scan, the archive and the fetch of the base branch from the mirror into the git directory take
no token, since they are local and short.

A cancel during the mirror fetch leaves the mirror as the fetch left it, and the next run fetches again. A cancel
during the clone returns no workspace to the run. A cancel during the push leaves the `origin` entry of the git directory to the
`finally` block of the pusher, and the remote may or may not have received the branch, so the action runs again later
and pushes the branch again in its `PushMode`.

## Failure modes

| Situation | Result |
|---|---|
| `<DataRoot>/workspaces/<runId>` already exists | `CreateAsync` throws `InvalidOperationException` before it clones |
| `<DataRoot>/gitdirs/<runId>.git` already exists | `CreateAsync` throws `InvalidOperationException` after the clone |
| The git directory lacks the base commit after the fetch | `CreateAsync` throws `InvalidOperationException` |
| `CheckOutAsync` or `CreateAsync` with `FromWorkspace` names a commit that the agent branch of the source git directory is not at | the clone is deleted again and the call throws `InvalidOperationException`, so no folder is left under `<DataRoot>/workspaces/` |
| The agent leaves a file in its workspace that it never committed | a checkout and a continued workspace do not have it, because both are cloned from the git directory and never read the folder |
| The git directory of the source is gone | `CheckOutAsync` and `CreateAsync` with `FromWorkspace` fail in the clone |
| The agent replaces `.git` with a file or a symlink, sets `core.worktree`, adds alternates or `commondir`, or links an entry inside `.git` | nothing, because no member of `IWorkspaceGit` opens that `.git`. The commit, the scan and the push work on the real files and the git directory |
| `CommitChanges` finds no difference from the base commit | it returns `null` |
| The agent commits, deletes `agent/<taskId>` or checks out another branch in its own `.git` | `CommitChanges` ignores it and commits the files once on the base commit |
| The agent writes `.git/MERGE_HEAD` | the commit still has the base commit as its only parent |
| The agent leaves a nested repository, a `.git` path or a `.GIT` path in the workspace | the commit leaves it out, and no gitlink enters the tree |
| The base commit holds a gitlink or a path with a `.git` segment | `CommitChanges` throws `InvalidOperationException` before it writes the tree |
| `user.name` or `user.email` is not set | `GitConfigCommitAuthor.Read` throws `InvalidInputException` when `RunPreparation` reads the author, so the attempt fails before any container, run id or record exists and the task is queued again |
| `PushBranchAsync` gets a commit that the branch of the git directory does not point at | it throws `StateChangedException` and pushes nothing, and the dispatcher fails the action at once |
| A workspace location is not a direct child of `<DataRoot>/workspaces/` | `GitDirFor` and `ArchiveFor` throw `UntrustedWorkspaceException`, so a commit, scan, push, `DeleteGitDirectory` or archive never touches another folder |
| The remote refuses the ref, for example because `refs/heads/agent/<taskId>.lock` exists there | `PushBranchAsync` throws `PushRejectedException` naming the reference and the message |
| A fast-forward push meets a remote branch that gained a commit after the workspace was made | `PushBranchAsync` throws `PushRejectedException` with `<branch> is not a fast-forward of <tip>` before it pushes, and the remote branch is unchanged. A fast-forward push that the remote refuses for another reason keeps the remote's message. `PushRejectedException` is a `StateChangedException`, so the dispatcher fails the action at once and the task goes to `needs_human` |
| A continuation runs on a pull request whose branch is gone from the mirror | `CreateAsync` throws `StateChangedException` `The branch <branch> does not exist on the remote.` and the task goes to `needs_human` with that text |
| A continuation runs on a branch that no longer holds the last pushed commit | `CreateAsync` throws `StateChangedException` `The branch <branch> no longer holds the last pushed commit <sha>.` and the task goes to `needs_human` with that text |
| The agent branch and the base branch share no history | `MergeBase` throws `StateChangedException` and the attempt ends in `needs_human` with its message |
| GitHub limits the rate, answers 5xx, cannot be reached or times out | the call throws `TransientException`, see [Failures of GitHub](#failures-of-github) |
| GitHub refuses the token with 401 or 403 | the call throws `UnavailableException` |
| GitHub refuses the check runs or the combined status of a commit | `ChecksOfAsync` throws `UnavailableException`, see [The checks of a commit](#the-checks-of-a-commit) |
| Fewer check runs come back than their count says | `ChecksOfAsync` throws `UnavailableException` with `GitHub gave <n> of <count> check runs for <owner>/<name>.` |
| GitHub answers 404 or 410 to a read of `FindItemAsync` | it returns null |
| GitHub moved the item that `FindItemAsync` asks for to another repository | it returns null |
| GitHub answers 404, 410 or any 4xx other than 401, 403 and 429 to a command | the call throws `StateChangedException` whose message names the subject of the call, which is `<owner>/<name>#<number>` for one issue or pull request, `<owner>/<name>` for a list or a create and `the user of the token` for `IdentityAsync` |
| An open pull request with the head and the base already exists | `PullRequestPublisher` leaves it open and replaces its body when the body differs. No second pull request is created |
| The pull request of a continuation was closed after the gate read `merge_state` | `PullRequestPublisher.UpdateAsync` finds no open pull request, throws `StateChangedException` and creates nothing |
| A branch is not `agent/` followed by a task id | `AgentBranch.Parse` throws `InvalidInputException`, so no such `Workspace` exists to push. The refspec of the push cannot carry a second ref |
| The agent adds `url.<base>.insteadOf` to the workspace config | the push ignores it, because it goes through the git directory and sets the remote URL itself |
| The token is cancelled during the mirror fetch or the clone | The transfer stops and an `OperationCanceledException` reaches `RunService`, which ends the run with `Cancelled`, see [Cancellation](#cancellation) |
| The token is cancelled during the push | The transfer stops, the dispatcher rethrows and the action stays `pending` with no attempt counted, see [Outbox](outbox.md#retries-and-failure) |
| A run archives its workspace | the folder is archived to `<DataRoot>/kept/<runId>.tar` and deleted. Listing the tar is safe. Extracting it and running git in the result would run whatever the agent wrote into `.git/config`, so never do that |
| The delete of a finished run's workspace fails | the outcome stays, `error` of `record.json` starts with `could not delete the workspace: <message>`, and `Archive` archives the leftover workspace |
| The archive fails | `Archive` returns the message in `Failure`, the folder stays where it was, the outcome is unchanged and `error` of `record.json` names `could not archive the workspace: <message>` (after an earlier message, if there is one) |
| The delete of the git directory fails | the outcome is unchanged and `error` of `record.json` names `could not delete the git directory: <message>` |
| The data root is wider than mode 0700 | `StorageLayout.EnsureDataRoot` sets it to 0700 before the stores write under it |

## Tests

`tests/Cade.Tests/Adapters/Local/` and `tests/Cade.Tests/Architecture/` need no Docker and no network. Every test builds its
repositories with `TempRepo` in `tests/Cade.Tests/Support/Workspaces/` under a temporary directory, so these tests belong
to the "everything else" category of [Testing](testing.md).

| Test | What it proves |
|---|---|
| `Mirror_is_created_then_fetched` | the first call creates the mirror and the second brings in a new commit |
| `Mirror_tracks_every_branch` | a second branch of the source appears in `refs/heads/` of the mirror |
| `Workspace_starts_on_agent_branch_at_base_commit` | the branch is `agent/t1`, `HEAD` and `BaseCommit` equal the source's `main`, the files are checked out |
| `Workspace_has_no_alternates` | the clone has no `objects/info/alternates` |
| `Cancelled_token_creates_no_workspace` | `CreateAsync` with a cancelled token throws `OperationCanceledException` and creates neither the workspace nor the mirror |
| `Create_throws_when_the_run_directory_exists` | a second `CreateAsync` with the same run id throws `InvalidOperationException` |
| `Clone_deletes_the_folder_on_a_failed_check` | a base branch equal to the agent branch makes `CreateAsync` throw `NameConflictException` and leaves no workspace folder |
| `Workspace_shares_no_object_files_with_the_mirror` | `find -links +1` over the workspace's objects prints nothing |
| `Workspace_has_no_origin_remote` | the workspace has no remote |
| `Reads_identity_from_repository_config` | `GitConfigCommitAuthor.Read` returns the local `user.name` and `user.email` |
| `Non_agent_branches_are_rejected` | `main`, `feature/x`, `agentx/1` and `agent/` are refused by `AgentBranch.Parse` with `InvalidInputException` |
| `Agent_branch_is_accepted` | `agent/t1` passes `AgentBranch.Parse` |
| `For_builds_the_agent_branch` | `AgentBranch.For` of the task id `t1` gives `agent/t1` |
| `Rejects_empty_whitespace_and_control_characters` | `BranchName.Parse` refuses an empty name, a space, a newline and a tab |
| `Accepts_a_branch_with_slashes_and_dots` | `release/1.0` is a valid `BranchName` |
| `All_changes_become_one_commit_on_the_base` | a changed, a new and a deleted file make one commit on the base commit in the git directory with the given author, committer and message |
| `No_changes_returns_null` | an untouched workspace gives `null` |
| `Ignored_files_are_not_committed` | a file under an ignored `bin/` is left out and a plain file is committed |
| `Agent_git_directory_is_never_committed` | after the agent edits its `.git/config`, adds a hook and commits twice, no tree entry has a `.git` segment and the only parent is the base commit |
| `Agent_git_config_cannot_widen_the_commit` | `core.worktree` in the agent's config does not pull a file from outside into the tree |
| `Agent_merge_state_adds_no_parent` | a `.git/MERGE_HEAD` naming an agent commit does not become a second parent |
| `Nested_repository_is_left_out` | a folder with its own repository has no tree entry and no gitlink, and other changes are committed |
| `Upper_case_dot_git_is_left_out` | a file in `.GIT/` is not in the tree |
| `Secret_scan_reads_the_commit_from_the_git_directory` | the scan finds a token after the agent's `.git` was tampered with and then deleted |
| `Token_value_in_a_new_file_is_found`, `Sk_ant_pattern_in_a_modified_file_is_found`, `Token_value_in_a_file_name_is_found`, `Token_value_in_a_directory_name_is_found`, `Clean_commit_returns_null` | the scan cases of [Run records](run-records.md#secret-scan) on the git directory |
| `FindSecret_finds_a_token_in_the_old_path_of_a_renamed_file` | a token in the old path of a renamed file is found without any config |
| `Compare_lists_every_kind_of_change` | an added, a modified, a deleted and a renamed file give four entries in path order, and the rename has its old path |
| `Renamed_file_carries_its_old_path` | a file that is renamed and edited is `Renamed`, carries the `Rename` of its old path and has its added line |
| `Lines_are_the_added_and_removed_lines` | `one`, `two` to `one`, `three` gives the added line `three` and the removed line `two` |
| `Binary_file_has_no_lines` | a file with a NUL byte has `IsBinary` set and empty line lists |
| `Compare_spans_several_commits` | two commits after the base give the files of both |
| `Each_file_carries_its_own_patch` | the patch of one file holds its own added line and no line of another file |
| `Agent_config_does_not_change_the_comparison` | `diff.renames` set to false in the agent's `.git/config` still gives a rename |
| `Compare_throws_when_a_commit_is_missing` | a missing `from` or `to` commit throws `InvalidOperationException` |
| `Read_file_gives_each_case_and_throws_for_a_missing_commit` | a file gives `Text` with its content, a missing path gives `Missing`, a folder gives `NotRegular`, a binary file gives `Binary`, and a missing commit throws `InvalidOperationException` |
| `Read_file_gives_not_regular_for_a_changed_symbolic_link` | a symbolic link committed under the name of a file is in the change set and gives `NotRegular`, and a regular file next to it still gives its text |
| `Read_file_text` | a file in a folder gives `Text` with its UTF-8 content |
| `Read_file_missing` | a path with no entry, one under an existing folder, one under an absent folder and a file read at a commit before it was added give `Missing` |
| `Read_file_not_regular` | a folder, a symbolic link and a submodule at the path, and a file, a link to a file or a link to a folder where a folder of the path should be, give `NotRegular` |
| `Read_file_binary` | a file with a NUL byte gives `Binary` |
| `Push_sends_the_expected_commit` | the remote branch equals the commit |
| `Push_refuses_a_branch_that_is_not_at_the_expected_commit` | a push of another commit throws `StateChangedException` and the remote stays empty |
| `Push_twice_from_the_same_git_directory_succeeds` | a second push of the same commit leaves the remote branch at that commit |
| `Push_works_after_the_workspace_folder_is_deleted` | after `DeleteWorkspace`, the push still publishes the commit |
| `Rejected_push_throws` | a `refs/heads/agent/t1.lock` file in the remote makes the push throw `PushRejectedException` |
| `Agent_git_config_does_not_redirect_the_push` | an `insteadOf` entry in the agent's config does not move the push to the decoy repository |
| `Cancelled_token_pushes_nothing` | a push with a cancelled token throws `OperationCanceledException` and the remote has no agent branch |
| `Push_refuses_a_workspace_location_outside_the_workspaces` | a location outside `<DataRoot>/workspaces/` throws `UntrustedWorkspaceException` |
| `Agent_git_tampering_never_reaches_the_commit_or_the_push` | 6 rows, a `core.worktree`, a `.git` file, a symlinked `.git`, alternates, `commondir` and a symlink inside `.git` leave the commit, the scan and the push working on the true files, and the refs of the other repositories stay as they were |
| `Checkout_holds_the_commit_and_no_uncommitted_file` | the checkout has the committed file and not the uncommitted one, its `HEAD` is the commit, it lies at `<DataRoot>/workspaces/<runId>`, has no remote and has no git directory |
| `Checkout_of_a_commit_that_is_not_the_branch_tip_is_refused` | the call throws `InvalidOperationException` and no folder exists |
| `Discard_removes_a_checkout` | the folder is gone and the git directory of the source stays |
| `Continued_workspace_starts_at_the_earlier_commit` | the files, `HEAD` and `BaseCommit` are those of the earlier commit, an uncommitted file is absent, the new git directory holds the base and the earlier commit |
| `Commit_in_a_continued_workspace_has_the_earlier_commit_as_parent` | the new commit has exactly the earlier commit as its parent |
| `Push_of_a_continued_workspace_carries_both_commits` | the remote branch is the new commit, its parent is the earlier commit and that one's parent is the base |
| `Continued_workspace_needs_only_the_earlier_git_directory` | creation succeeds after the earlier workspace folder was discarded |
| `Pull_request_start_begins_at_the_branch_tip` | the files, `HEAD`, `BaseCommit` and the branch of the git directory are those of the branch tip, there is no remote and the base branch is in the git directory |
| `Owner_commits_on_the_branch_are_kept` | with the owner's commit on the branch the workspace starts at it, holds both files, and the next commit has it as its parent |
| `Branch_without_the_last_pushed_commit_is_refused` | a branch moved off the base gives `StateChangedException` with the commit and leaves no folder and no git directory |
| `Last_pushed_commit_unknown_to_the_mirror_is_refused` | a commit the mirror does not have gives the same refusal |
| `Missing_branch_is_refused` | a branch the remote does not have gives `StateChangedException` and leaves no folder |
| `Workspace_from_base` | the origin `FromBase` starts at the base branch while the source also has the agent branch, and the git directory holds the base branch and no agent branch |
| `Workspace_from_an_earlier_workspace` | the origin `FromWorkspace` starts at the earlier commit, and the git directory holds the agent branch at that commit and the base branch |
| `Workspace_from_the_pull_request_branch` | the origin `FromBranch` starts at the branch tip, and the git directory holds the agent branch at that tip and the base branch |
| `Merge_base_is_where_the_branch_left_the_base` | with the base branch moved on, the merge base is the commit the branch left |
| `Merge_base_follows_a_merge_of_the_base_into_the_branch` | after a merge of the base branch into the branch, the merge base is the merged base commit |
| `Merge_base_of_unrelated_histories_is_refused` | `StateChangedException` with the two branch names |
| `Ancestor_is_found_on_the_history_of_the_descendant` | a commit is an ancestor of itself and of its child, and not the other way round |
| `Fast_forward_push_moves_the_branch` | a commit on top of the remote tip is pushed without `+` |
| `Fast_forward_push_refuses_to_overwrite_a_newer_remote_commit` | the remote branch holds a commit the workspace does not have, the push throws `PushRejectedException` with `agent/t1 is not a fast-forward of <tip>` and the remote stays at that commit |
| `Push_that_is_not_a_fast_forward_is_refused_before_the_push` | the remote tip is a commit of the git directory that is not in the history of the pushed commit, the push throws `PushRejectedException` with the text of the check, which the push itself never gives, the remote stays at its tip and does not hold the pushed commit |
| `Fast_forward_push_keeps_the_remote_message_for_another_rejection` | a rejection that is no non-fast-forward gives `The remote rejected the push (...)` and not the fast-forward text |
| `Force_push_still_replaces_the_branch` | with `PushMode.Force` the same push replaces the remote branch |
| `Create_makes_an_orchestrator_git_directory_outside_the_workspace` | `<DataRoot>/gitdirs/<runId>.git` is a bare repository that holds the base commit |
| `Retain_archives_the_workspace_and_removes_the_folder` | the tar is `<DataRoot>/kept/<runId>.tar`, holds `README.md` and `.git/HEAD`, and the folder is gone |
| `Archive_stores_symlinks_without_following_them` | a link to `/etc/hostname` is a symbolic link entry |
| `Archive_works_after_the_agent_removed_permissions` | a folder and a file with mode 000 are archived |
| `Retain_of_a_missing_folder_reports_a_failure` | no archive and a failure message |
| `Archive_result_is_archived_or_not_archived` | the first archive of a workspace is `Archived` with its workspace and tar path, and a second one is `NotArchived` with its workspace and the message that the folder does not exist |
| `Release_removes_only_the_git_directory` | the git directory is gone, the folder stays, and a second call does not throw |
| `Discard_keeps_the_git_directory` | the folder is gone, the git directory stays |
| `Sweep_archives_every_workspace_and_keeps_named_git_directories` | two archives, the kept git directory stays and two are removed |
| `Sweep_archives_the_good_folder_and_names_the_one_that_cannot_be_archived` | one folder is archived, the other stays and `Failures` has one line that starts with its path |
| `Sweep_goes_on_after_a_git_directory_that_cannot_be_deleted` | the git directory that cannot be deleted is named in `Failures` and the next one is still removed |
| `Archive_leaves_out_a_unix_socket_and_still_removes_the_folder` | a bound Unix socket is not in the tar, the result is `Archived` and the folder is gone |
| `Unstorable_entry_is_skipped` | with a Unix socket, a FIFO and a file in a nested folder, the tar holds exactly the entries on disk except the socket, and the FIFO is a FIFO entry |
| `Archive_that_fails_in_the_middle_of_an_entry_reports_a_failure_and_keeps_the_folder` | a write error after some bytes of a large file gives a `Failure`, leaves the folder and leaves no `.tar` |
| `Sweep_of_an_empty_data_root_reports_nothing` | the report is zero, zero and no failures |
| `Git_directory_of_a_location_outside_the_workspaces_is_refused` | `UntrustedWorkspaceException` from `DeleteGitDirectory` and `GitDirFor` |
| `Discard_deletes_the_workspace_directory` | `DeleteWorkspace` removes the directory |
| `Git_directories_and_archives_live_under_the_data_root` | `GitDirs`, `Archives` and `GitDirFor` of `StorageLayout` |
| `Git_directory_of_a_location_that_is_not_a_workspace_folder_is_refused` | a sibling, a nested folder, a `..` path and the workspaces folder itself are refused |
| `Data_root_is_created_with_mode_700`, `Existing_wider_data_root_is_set_to_700`, `Narrower_data_root_is_left_alone` | `EnsureDataRoot` and the modes |
| `Branches_whose_name_is_not_a_task_id_are_rejected` | `agent/x:refs/heads/main`, `agent/../main` and `agent/Upper` are refused by `AgentBranch.Parse` |
| `Only_the_allowed_types_construct_a_repository` | no type of `Cade.Adapters.Local` outside the five allowed ones constructs a `LibGit2Sharp.Repository` |
| `The_scan_finds_the_owned_git_directory` | the IL scan finds `OwnedGitDirectory`, so a scan that sees nothing cannot pass |
| `Aborted_transfer_becomes_the_cancellation_of_the_token` | `GitCall.Run` turns a `UserCancelledException` into the `OperationCanceledException` of the cancelled token |
| `Abort_without_a_cancelled_token_passes_unchanged` | the same exception with a token that is not cancelled is rethrown as it is |
| `Missing_branch_or_commit_is_a_state_change` | the `NotFoundException` of LibGit2Sharp gives `StateChangedException` with the message and the exception inside |
| `Action_is_translated_the_same_way` | the overload for a call without a result maps the same way |
| `Other_git_failure_passes_unchanged` | any other `LibGit2SharpException` is rethrown as it is |

`tests/Cade.Tests/Adapters/GitHub/GitHubRepositoryHostTests.cs` needs no network. The three cases of the pull request state
and the identity case answer from a `StubGitHubServer` on the loopback address, whose `BaseAddress` the test gives to
`GitHubOptions.ApiBaseUrl`, see [Testing](testing.md#support-classes).

| Test | What it proves |
|---|---|
| `Clone_url_follows_the_template` | `test/sample` with the default template gives `https://github.com/test/sample.git` |
| `Push_target_uses_the_owner_and_the_token` | the user name is `test` and the password is the GitHub token |
| `Push_target_text_hides_the_token` | the text of the `RemoteTarget` does not contain the token |
| `Merged_pull_request_reads_as_merged` | a closed and merged pull request gives `Merged`, its head and its merge time |
| `Pull_request_closed_without_merge_reads_as_closed` | a closed pull request that was not merged gives `Closed` and its close time |
| `Open_pull_request_reads_as_open_with_no_change_time` | an open pull request gives `Open` and no time |
| `Identity_is_read_once_per_token` | two `IdentityAsync` calls and a `FindCommentAsync` with one token and an `IdentityAsync` with another token send two requests to `GET /user` |

`tests/Cade.Tests/Adapters/GitHub/GitHubIssueApiTests.cs` runs the eight issue members, `FindOpenPullRequestAsync` without a base and the labels of a pull request state against a `StubGitHubServer` with the
fake token `test-github-token` and the repository `test/sample`.

| Test | What it proves |
|---|---|
| `Token_user_is_read_from_the_user_endpoint` | `GET /user` gives the `HostUser` and the request carries the token |
| `Open_issue_list_filters_by_label_state_and_creator` | the query holds `labels=agent`, `state=open`, `creator=owner`, `per_page=100`, `sort=created` and `direction=asc` |
| `Pull_requests_in_the_list_are_marked` | an item with a `pull_request` object has `IsPullRequest`, and a null body reads as an empty text |
| `Missing_issue_reads_as_null` | a 404 on one issue gives `null` |
| `Deleted_issue_reads_as_null` | a 410 on one issue gives `null` |
| `Closed_issue_reads_as_closed` | the state `closed` gives `IssueState.Closed` |
| `Comments_are_read_since_the_time` | the query holds `since=2026-12-12T10:00:00Z` and the comments come back ordered by creation time with their ids, authors and times mapped |
| `Comment_with_the_marker_is_found` | the id of the comment that holds the marker, and `null` for another marker |
| `Comment_with_the_marker_by_another_user_is_ignored` | a comment of another user with the marker is skipped and the own comment is found, and `GET /user` is requested once for two lookups |
| `Created_comment_returns_its_id` | the id of the answer is returned and the request body holds the text |
| `Labels_are_added_in_one_request` | one `POST` with both label names |
| `Removing_a_label_that_is_not_there_succeeds` | a 404 on the `DELETE` throws nothing |
| `Open_pull_request_is_found_by_head` | the query holds `head=test:agent/t1`, `state=open` and `per_page=100`, and the number of the first result comes back |
| `Pull_request_state_carries_its_labels` | `GET /repos/test/sample/pulls/9` with two labels gives both names in `PullRequestSnapshot.Labels` |
| `Pull_request_state_without_labels_has_none` | a pull request answer without a `labels` key gives an empty list |
| `Other_errors_escape` | a 500 on the list throws a `TransientException` |

`tests/Cade.Tests/Adapters/GitHub/Items/GitHubItemReadTests.cs` and `GitHubCommitChecksTests.cs` in the same folder run
the reads of `IItemHost` against a `StubGitHubServer`.

| Test | What it proves |
|---|---|
| `An_issue_list_tells_issues_from_pull_requests` | an entry with a `pull_request` object is a pull request without its detail |
| `A_changed_list_asks_for_every_state_since_the_time` | the query holds `state=all` and the time as `since` |
| `A_merged_pull_request_reads_as_merged` | a closed entry whose `pull_request` object has `merged_at` is `Merged` |
| `A_missing_author_and_a_missing_text_are_data` | a null `user` gives the id 0 and `ghost`, and a null body gives an empty text |
| `A_single_pull_request_comes_with_its_detail` | the head, both branches and the draft flag are those of the pull request answer |
| `An_item_that_is_gone_reads_as_null` | a 404 and a 410 on the issue give null |
| `An_issue_that_was_transferred_is_gone` | an answer whose `url` names another repository gives null, with another number after one request and with the same number after the repository was read too |
| `An_issue_of_a_renamed_repository_is_found` | an answer whose `url` names the new name of the repository gives the item |
| `A_failed_run_or_a_failed_status_reads_as_failed` | one failed run, or the combined state `failure`, gives `Failed` |
| `A_run_that_still_works_or_a_pending_status_reads_as_running` | a run `in_progress`, or a pending state with a count of 1, gives `Running` |
| `A_commit_without_a_check_reads_as_none` | no run and a count of 0 give `None` |
| `Neutral_and_skipped_runs_pass` | `success`, `neutral` and `skipped` give `Passed` |
| `An_unknown_word_reads_as_failed_or_running` | an unknown conclusion gives `Failed` and an unknown status gives `Running` |
| `Runs_that_did_not_all_come_back_are_unavailable` | a count of 3 with one run throws `UnavailableException` |
| `A_refused_read_is_unavailable` | a 403 to the check runs throws `UnavailableException` |

`tests/Cade.Tests/Application/Outbox/Labels/OwnerLabelTests.cs` checks which names `OwnerLabel` takes.

| Test | What it proves |
|---|---|
| `The_six_labels_of_CADE_are_refused_in_any_case` | `agent` and the five writable labels are refused, as written and in upper case |
| `A_name_with_a_slash_a_space_and_a_percent_sign_is_a_label` | `trial/needs 100%` is taken and `Value` is the text |
| `An_empty_a_long_and_a_padded_name_are_refused` | an empty text, 51 characters, a space at either end, a line break, `.` and `..` are refused |

`tests/Cade.Tests/Adapters/GitHub/Items/GitHubItemWriteTests.cs` runs the writes of `IItemHost` against a
`StubGitHubServer`.

| Test | What it proves |
|---|---|
| `A_merge_sends_the_head_and_asks_for_a_merge_commit` | one `PUT` whose body holds the commit as `sha` and `merge` as `merge_method` |
| `A_merge_that_GitHub_refuses_is_a_changed_state` | a 405 and a 409 throw `StateChangedException` with the message of GitHub |
| `An_answer_that_did_not_merge_is_a_changed_state` | a 200 with `merged` false throws `StateChangedException` with that message |
| `A_close_sends_the_state_closed` | one `PATCH` whose body holds `closed` as `state` |
| `A_label_name_is_escaped_in_the_address` | the removal of `trial/needs 100%` sends the name as `trial%2Fneeds%20100%25` |
| `A_label_that_stays_after_its_removal_is_a_changed_state` | a read after the removal that still lists the label throws `StateChangedException` |
| `The_start_label_is_the_word_of_AgentLabels` | one `POST` to the labels of the issue whose body holds `agent` |

`tests/Cade.Tests/Adapters/GitHub/GitHubCallsTests.cs` fakes each Octokit exception and needs no server.

| Test | What it proves |
|---|---|
| `Failures_that_may_pass_later_are_transient` | a rate limit, a secondary rate limit, an abuse limit, a 429, a 500, a 503, an `HttpRequestException` and a timeout give `TransientException` with the subject in the message and the Octokit exception inside |
| `Refused_token_is_unavailable` | a 401 and a 403 give `UnavailableException` |
| `Missing_target_of_a_command_is_a_state_change_that_names_it` | a 404 and a 410 give `StateChangedException` that names `test/sample#7` |
| `Other_refusal_is_a_state_change_with_the_answer_of_github` | a 422 gives `StateChangedException` with the message of GitHub |
| `Lookup_returns_missing_for_a_404_or_410` | the lookup form returns `null` for both |
| `Lookup_translates_every_other_failure` | a 502 on a lookup still gives `TransientException` |
| `Cancellation_of_the_caller_passes_unchanged` | a `TaskCanceledException` while the token is cancelled is rethrown as it is |

The calls that create and update a pull request have no automated test of their own. The choice among them is tested in
`tests/Cade.Tests/Application/Delivery/PullRequests/PullRequestPublisherTests.cs` against `FakeRepositoryHost`, and
`One_finder_serves_publisher_and_resolver` runs the finder of `GitHubRepositoryHost` against a `StubGitHubServer`.

| Test | What it proves |
|---|---|
| `First_publish_creates_the_pull_request` | with no open pull request the publisher creates one and returns number 1 |
| `Second_publish_updates_the_body_instead_of_creating` | a second publish with another body creates nothing and replaces the body of the open pull request |
| `Same_body_is_not_updated_again` | a second publish with the same body updates nothing |
| `Update_only_without_an_open_pull_request_is_refused_and_creates_nothing` | `UpdateAsync` with no open pull request throws `StateChangedException` that names the number and creates nothing |
| `Update_only_with_an_open_pull_request_updates_the_body` | an update-only publish of an open pull request replaces the body |
| `One_finder_serves_publisher_and_resolver` | the publisher and `IssueTargetResolver` find pull request 9 through the one `FindOpenPullRequestAsync`, the publisher's query holds the head and `base=main`, and the resolver's holds the head and no base |

`PushBranchHandlerTests` in `tests/Cade.Tests/Application/Outbox/PullRequests/` pushes through the real local adapter, see
[Outbox](outbox.md#tests).

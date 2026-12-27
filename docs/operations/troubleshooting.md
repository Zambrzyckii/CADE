# Troubleshooting

## Purpose

This page lists the problems met while building and running stage 0, and the risks found in code review, each with its
symptom and its fix. Most entries were met in real runs. A symptom that says "found in review" came from a code
review, and a symptom that says "none yet" marks a risk that has not happened. The fix is in the code or the scripts
at this commit unless the entry says otherwise. The entries are grouped by area.

| Area | Entries |
|---|---|
| Sandbox image | 6 |
| Network and proxy | 10 |
| Git and delivery | 19 |
| Configuration and tests | 6 |
| Real runs | 6 |

## Sandbox image

### The hook reads an empty command and lets a push through

- Symptom: a fake `node` placed first on `PATH` made `block-push.sh` read an empty command and exit 0. The image puts
  `/home/agent/.local/bin`, which the agent can write, first on `PATH`.
- Cause: the hook called a bare `node`. An environment variable such as `NODE_OPTIONS` could also reach it, which is an
  assumption and was not verified.
- Fix: the hook starts Node as `/usr/bin/env -i /usr/local/bin/node` (`harness/managed/hooks/block-push.sh`), an
  absolute path with an empty environment, and the script sets `PATH=/usr/bin:/bin` and calls no other command by name.
  The check `hook ignores agent PATH and NODE_OPTIONS` in `scripts/verify-sandbox-image.sh` plants silent fakes of
  `node`, `tr` and `env` and a `NODE_OPTIONS` script, and expects exit 2. See [Managed settings](../architecture/managed-settings.md).

### The image check passes when the image does not exist

- Symptom: the first draft of the check `managed settings read-only` printed `ok` with no image, because
  `test -w` also fails when `docker run` fails.
- Fix: the check runs `test -f "$1" && ! test -w "$1"` with the file as `$1` and requires exit 0
  (`scripts/verify-sandbox-image.sh`). With no image every check prints `FAIL` with exit 125 and the Docker message
  `No such image: cade/sandbox:2.1.356`.

### Every image check prints `FAIL` with exit 125

- Symptom: all thirty lines of `scripts/verify-sandbox-image.sh` are `FAIL`, each with `exit 125` and the Docker
  message `No such image`.
- Cause: the image does not exist on this machine. The script passes `--pull=never`, so Docker does not look for it
  on Docker Hub.
- Fix: run `scripts/build-sandbox-image.sh`, or pass the name of an image that exists as the one argument.

### The agent could replace Node or the hook and defeat the push hook

- Symptom: `FAIL node not writable by agent` or `FAIL hooks not writable by agent` in
  `scripts/verify-sandbox-image.sh`.
- Cause: the hook starts `/usr/local/bin/node` with `env -i`, which removes the agent's `PATH` and `NODE_OPTIONS`
  from the hook. It does not protect the files themselves. If `agent` can write `/usr/local/bin/node`,
  `/etc/claude-code/hooks/block-push.sh` or `/etc/claude-code/hooks/read-command.js`, the agent can replace it with a
  script that exits 0, and the hook lets `git push` through. The checks do not test `/bin/sh`
  and `/usr/bin/env`, which the hook also runs and which are owned by root in the image.
- Fix: each check fails when `agent` can write one of the files or the directory that holds them, which are
  `/usr/local/bin` and `/etc/claude-code/hooks`. A writable directory lets the agent delete the file and put another one in its
  place. The first image failed this check. `tar` kept the owner stored in the Node tarball, which is uid
  1000 and the same as the uid of `agent` on the machine that built the image. The Dockerfile now extracts the
  tarball with `tar --no-same-owner`, so `/usr/local`, `/usr/local/bin` and `node` belong to root.

### A `cade/*` image could be pulled from Docker Hub

- Symptom: none yet, and the point is to keep it that way. The `cade` namespace on Docker Hub belongs to someone else,
  so a `docker run` or a `FROM` of a missing local `cade/sandbox` image could pull a stranger's image.
- Fix: scripts pass `--pull=never` to `docker run` (`scripts/verify-sandbox-image.sh`) and `--pull=false` to
  `docker build` (`scripts/build-test-images.sh`). `scripts/build-test-images.sh` first checks that
  `cade/sandbox:2.1.356` exists locally and otherwise prints `build-test-images.sh: run scripts/build-sandbox-image.sh first`
  and exits 1.
  A bare `docker run cade/sandbox:2.1.356` typed by hand has no such protection.

### The fake Claude image overwrites the real binary

- Symptom: the first build of `cade/fake-claude:test` wrote the fake script through the `claude` launcher symlink and
  replaced the real 296 MB binary under `.local/share/claude/versions/2.1.340` in that image.
- Fix: the Dockerfile removes the symlink before it copies the script
  (`tests/Cade.Tests/FakeClaude/Dockerfile`), so the launcher itself is replaced. The first build also left an
  untagged image behind, which is only disk space.

## Network and proxy

### A sandbox reaches the host through the bridge gateway

- Symptom: a probe container on the old network `cade-sandbox` read the banner of the host's sshd on port 22 through the
  bridge gateway address, although the network is `internal`.
- Fix: every run network sets `com.docker.network.bridge.gateway_mode_ipv4: isolated` (`DockerRunNetworks.CreateParameters`
  in the worker), so the bridge has no IPv4 address. The probe network of `scripts/check-egress.sh` is created with the
  same options by `create_run_network` in `scripts/lib/docker.sh`. The sixth line of the script, `ok host bridge blocked`,
  asks the host for the IPv4 addresses of the probe network's bridge. If it prints `FAIL host bridge: allowed, expected blocked`, compare the
  options of `create_run_network` with `DockerRunNetworks.CreateParameters`. See
  [Egress proxy](../architecture/egress-proxy.md).

### An IP address could pass the allowlist through reverse DNS

- Symptom: found in review. Squid compares a destination by reverse lookup when the target is an IP address, so an IP
  whose PTR record names an allowed host could match.
- Fix: `acl allowed_hosts dstdomain -n ...` in `deploy/squid.conf`. With `-n` only the host name from the request is
  compared and a literal IP never matches.

### A probe without the proxy proves nothing

- Symptom: the probe behind `ok https://example.com (no proxy) blocked` fails at name resolution, so it says nothing about routes.
- Fix: `scripts/check-egress.sh` has a second probe, `ok https://1.1.1.1 (no proxy) blocked`, a literal IP address that
  needs no DNS. The expected output is seven lines, with the database row at the end, one more line for the run event
  broker when its container exists, and one for the panel when something listens on its port.

### `squid -k parse` exits with 127

- Symptom: `docker exec cade-proxy squid -k parse` prints `squid: executable file not found in $PATH`.
- Fix: the binary in the `ubuntu/squid` image is `/usr/sbin/squid-gnutls`. Run
  `docker exec cade-proxy /usr/sbin/squid-gnutls -k parse` and expect exit 0 and only `Processing` lines.

### No sandbox has egress after a restart

- Symptom: after a reboot or a restart of `cade-proxy` no sandbox reaches an allowed host, and
  `scripts/check-egress.sh` prints `FAIL` for `api.anthropic.com` and `registry.npmjs.org`. `docker ps` shows the proxy as
  `Up`, with `(unhealthy)` when it has the health check. `docker exec cade-proxy pebble logs squid` prints
  `FATAL: Squid is already running: Found fresh instance PID file (/run/squid.pid) with PID <n>`.
- Cause: the last stop left `/run/squid.pid` in the container, and its number belongs to another process after the start.
  Squid then exits with 1 and pebble starts it again about every 30 seconds. An ordinary shutdown of the PC is enough, and
  without the fix about half of the restarts in a test failed.
- Fix: `pid_filename none` in `deploy/squid.conf`, so there is no file to leave behind, and a health check in
  `deploy/compose.yaml` that shows a dead Squid. A container from before the fix is recreated once, see
  [Setup](setup.md#upgrade-an-existing-installation). Do not trust `docker exec cade-proxy pebble services`, which can print
  `active` between two failed starts. See [Egress proxy](../architecture/egress-proxy.md#no-pid-file).

### A missing network leaves a created container behind

- Symptom: `StartContainerAsync` throws because the network of the spec does not exist, and the container is already
  created. Its name stays taken and the caller has no handle to remove it.
- Fix: `DockerSandboxRuntime.StartAsync` removes the container and rethrows when the start fails
  (`src/Cade.Adapters.Docker/DockerSandboxRuntime.cs`). See [Sandbox runtime](../architecture/sandbox-runtime.md).

### A run network is left behind

- Symptom: `docker network ls --filter label=cade.role=run-network` lists a network `cade-run-<run id>` after the run
  ended. The worker logs the warning `Could not remove run network <name>` when the removal failed, and a killed worker
  logs nothing.
- Cause: Docker deletes a network only when no container is attached, and the worker removes the network after the
  sandbox. A killed worker never gets to remove it, and a daemon that was busy can fail the removal.
- Fix: none is needed. The startup sweep of the next worker removes every network with the label
  `cade.role=run-network` and logs the count. To remove one by hand, run `docker network disconnect -f <network> cade-proxy`
  and then `docker network rm <network>`. See [Worker](../architecture/worker.md#startup-sweep).

### A sidecar is not ready

- Symptom: none yet. The task would go back to `queued` with the reason `orchestrator error before the agent: Sidecar postgres did not
  become ready: <state>` or `Sidecar postgres was not ready within 60 s.` No sandbox started, and no container or network
  of that run is left.
- Cause: the container of the sidecar stopped, for example because of a wrong value in `environment`, its healthcheck
  reported `unhealthy`, or the healthcheck did not succeed within 60 seconds. The `ready` command may be wrong, or the
  memory limit may be too small for the service.
- Fix: the failed sidecar is removed, so run the same image by hand with the `environment` of `sidecars.json` and read its
  output. Then correct `ready`, `environment`, `tmpfs` or `memoryBytes` in `harness/projects/<project>/sidecars.json`. The
  next attempt reads the file again. See [Sandbox runtime](../architecture/sandbox-runtime.md#sidecars).

### A sidecar image is missing

- Symptom: none yet. The task would go back to `queued` with the reason `orchestrator error before the agent: Sidecar image
  'postgres:17.11' is not on this machine. Run docker pull postgres:17.11.`
- Cause: the adapter never pulls an image, so an image that is not on the host stops the run. The sidecar image of Claushh
  is the `POSTGRES_IMAGE` of `deploy/cade.env`, which `cade-postgres` normally pulls.
- Fix: run the `docker pull` command from the message, or start the compose services with
  `docker compose -f deploy/compose.yaml up -d --wait`. The next attempt starts the sidecar.

### NuGet restore floods the proxy log with denied requests

- Symptom: during a restore the log gets about 950 `TCP_DENIED/403` lines for plain HTTP requests to hosts such as
  `ocsp.digicert.com` and `crl3.digicert.com`, and the run still succeeds.
- Cause: NuGet checks the revocation status of package signatures and the proxy allows only the hosts on the list.
- Fix: none yet. Stage 0 left `deploy/squid.conf` unchanged because nothing failed. The two options for stage 1 are to allow
  the revocation hosts in `deploy/squid.conf` or to set `NUGET_CERT_REVOCATION_MODE=offline` in the sandbox.

## Git and delivery

### libgit2 rejects a path as the remote of a fetch

- Symptom: `Commands.Fetch` documents a remote name or URL, but it rejects a filesystem path as a name.
- Fix: `OwnedGitDirectory.Create` adds a temporary remote named `mirror` that points at `file://<mirror>` in the
  orchestrator's git directory and fetches from that name (`src/Cade.Adapters.Local/WorkspaceGit/OwnedGitDirectory.cs`).
  The push never goes through the workspace's own repository. See [Git delivery](../architecture/git-delivery.md).

### libgit2 cannot push to a non-bare repository

- Symptom: a local push fails with `local push doesn't (yet) support pushing to non-bare repos`.
- Fix: a push target on the local disk must be bare. `RunScenario` creates the remote with `TempRepo.Create(bare: true)`
  (`tests/Cade.Tests/Support/RunScenarios/RunScenario.cs`), pushes the seed repository's `main` into it and gives its path to
  `FakeRepositoryHost`, which returns it as the clone URL and the push target.

### A check of the agent's `.git` could miss a way to redirect git

- Symptom: found in review. A list of checks on the workspace's `.git` accepted a `.git/commondir` file naming another
  repository and a `.git/objects` link to another repository's objects, and each new check left room for the next
  trick.
- Fix: nothing opens the workspace's `.git` any more. `OwnedGitDirectory` opens the orchestrator's own git directory
  `<DataRoot>/gitdirs/<runId>.git`, and the commit takes only the files of the workspace, with every `.git` path and every
  nested repository left out (`src/Cade.Adapters.Local/WorkspaceGit/WorkspaceCommitter.cs`). The six violations of
  `Agent_git_tampering_never_reaches_the_commit_or_the_push` leave the commit, the scan and the push unchanged.

### Git in an archived workspace runs the agent's configuration

- Symptom: none yet, and the point is to keep it that way. A failed run archives its workspace, and the agent wrote the
  `.git/config` there. A `git status`, a git-aware shell prompt or an IDE opened in an extracted copy would run its
  `core.fsmonitor`, `core.pager` or a hook as you, where the secrets file is readable.
- Fix: `RunFinalizer` calls `IWorkspaceStore.Archive` for every workspace it does not delete. It writes the folder to
  `<DataRoot>/kept/<runId>.tar` without following links and deletes the folder, so nothing sits on disk where a tool could
  discover it. The rule is never to run git or open a git-aware tool in an extracted archive, and to delete the
  extracted copy after you looked at it. If the archive fails, the outcome stays, the folder stays, the message is added
  to `error` of `record.json` as `could not archive the workspace: <message>`, and the folder must be treated the same
  way. Tests `Failed_agent_keeps_workspace_and_records_AgentFailed`, `Commit_with_a_secret_is_not_pushed` and the
  `Retain_*` and `Archive_*` tests.

### An agent-written `MERGE_HEAD` adds a second parent to the commit

- Symptom: found in review. `repo.Commit` read `MERGE_HEAD` from the workspace's `.git`, so the agent could add a
  forged parent.
- Fix: `WorkspaceCommitter` builds the tree from the index and the commit with
  `repo.ObjectDatabase.CreateCommit(..., [baseCommit], ...)` (`WorkspaceCommitter.CommitAll`), so
  the only parent is the base commit, and it reads no state from the agent's `.git`. Test
  `Agent_merge_state_adds_no_parent`.

### A push rejected by the remote returns normally

- Symptom: found in review. `Network.Push` returned with no exception when the remote refused a ref, for example when
  `refs/heads/agent/<task-id>.lock` existed, so a failed push looked like a successful one.
- Fix: `BranchPusher` keeps the `OnPushStatusError` result and throws `PushRejectedException` naming the ref
  and the message after the push (`BranchPusher.Push`). Test `Rejected_push_throws`.

### The test for the agent ref guard passes without the guard

- Symptom: found in review. `Push_outside_agent_refs_throws_before_any_network_call` still passed after the guard was
  removed.
- Fix: the guard is now the type. `AgentBranch.Parse` refuses a branch outside `agent/`, so no `Workspace` can hold
  one and the pusher is never asked to push it. Test `Non_agent_branches_are_rejected`
  (`tests/Cade.Tests/Domain/Repositories/AgentBranchTests.cs`).

### The run ends with an untrusted workspace or git entry message

- Symptom: the outcome is `OrchestratorError` and `Error` of `record.json` holds one of these messages. `'<path>' is
  not a direct child of '<DataRoot>/workspaces'.` or `The index holds the git entry '<path>', so no commit is made.`
- Cause: the first message means a workspace location was not a folder directly under `<DataRoot>/workspaces/`, and
  `StorageLayout.GitDirFor` threw `UntrustedWorkspaceException`. The second means the base commit holds a gitlink, which
  is a submodule, or a path with a `.git` segment, and `WorkspaceCommitter` refused to commit on top of it. Nothing was
  committed, scanned or pushed.
- Fix: for the first, find why the location differs from `StorageLayout.WorkspaceFor(run)`. For the second, the
  repository needs a base commit without submodules. See [Git delivery](../architecture/git-delivery.md).

### A push is rejected by the remote

- Symptom: the `last_error` of the `push_branch` row in `outbox_actions` starts with `The remote rejected the push (`,
  followed by the refused reference and the remote's message. The action is `failed` at once without a retry, the pull
  request action of that attempt is `skipped` and the task is in `needs_human`.
- Cause: the remote refused the ref and `BranchPusher` threw `PushRejectedException`, a `StateChangedException`, which
  the dispatcher does not retry. One cause is a `refs/heads/agent/<task id>.lock` file in the remote. The pull request
  was not requested.
- Fix: remove the cause on the remote, then retry the task. See the entry on a failed outbox action below.

### The run ends with a secret found message

- Symptom: the outcome is `SecretDetected`, `Error` of `record.json` is `secret found in commit: <label>` and the task is
  in `needs_human` with the same text as its `status_reason`. The label is the name of a secret key such as
  `CLAUDE_CODE_OAUTH_TOKEN`, or `Anthropic key prefix`. Nothing was pushed and no pull request exists.
- Cause: `ScanCommitStep` found the value of a loaded secret, or the text `sk-ant-`, in the content or in a path of
  the single commit the worker made from the workspace.
- Fix: none is needed for the run, because refusing is the intended result. The workspace is archived to
  `<DataRoot>/kept/<runId>.tar`. Read its files without running git, find what made the agent write the value, and run
  the task again with `cade retry`. The record names the label and never the value.

### The run ends with Cancelled

- Symptom: the outcome is `Cancelled`, `error` of `record.json` is `null` and the task is back in `queued` with the reason
  `attempt cancelled`. The container `cade-run-<runId>` is gone and the workspace is archived to
  `<DataRoot>/kept/<runId>.tar`.
- Cause: Ctrl+C, SIGTERM or SIGQUIT reached the worker, and `ConsoleLifetime` cancelled the token of the attempt. No step
  starts after the cancel, and the agent stops. The mirror fetch and the clone observe the cancel while
  data is transferred, and each checks it before it starts. A cancel before the run id exists leaves no record, and the
  task is queued again the same way.
- A stop spends no attempt. The queue raises `max_attempt` by one when it hands the task back, so any number of stops leaves
  the task in `queued` and never in `needs_human`. A worker that dies without a stop, for example after SIGKILL, leaves the
  lease to expire, and the reaper counts that as an attempt.
- Fix: none is needed for the run. The next worker claims the task again.
- A worker that a script starts in the background with `cmd &` ignores SIGINT and SIGQUIT, because a non-interactive
  shell starts such a command with both signals ignored. Stop that worker with SIGTERM (`kill <pid>`) to get the
  `Cancelled` record. SIGKILL leaves the container running until the next worker starts, see
  [the startup sweep](#what-the-startup-sweep-cleans-up-after-a-crash).
- A run also ends `Cancelled` when the worker lost the lease of its task, and then the worker does not hand the task
  back. The next entry covers a stop of one task.

### An agent works on a task that has to stop

- Symptom: none yet. An agent works on a task that should not go on, for example because the task asks for the wrong
  thing.
- Cause: a task in a leased state belongs to the slot that holds its lease. Neither `cade retry` nor a comment of the
  owner acts on it.
- Fix: stop that one task through the panel, see [Panel](../architecture/panel.md#commands-and-the-stop). The other agents of the worker go on.
  `GET /api/tasks` of the panel gives the key and the attempt of each task, as `task.key` and `attempt`. The request below
  uses the default port and answers 204.

  ```bash
  curl -i -H 'Origin: http://127.0.0.1:18080' -H 'Content-Type: application/json' -d '{"attempt": <attempt>}' \
    http://127.0.0.1:18080/api/tasks/<key>/stop
  ```

  A stop of the worker ends every agent of the worker instead and queues each of their tasks again, see
  [The run ends with Cancelled](#the-run-ends-with-cancelled).
- What a stop of one task leaves: the task is in `needs_human` with `stopped by the owner`. The worker finds the lease
  lost at its next renewal, which comes within `Cade:Queue:RenewSeconds`, 20 seconds by default. A run under way ends
  `Cancelled`, its sandbox is removed and its workspace is archived to `<DataRoot>/kept/<runId>.tar`. A commit that was
  not delivered is dropped. For an issue task the issue poller writes the failure report with that reason, and
  `cade retry <task>` or `/retry` on the issue queues the task again.

### A task is in `needs_human` because the run record was not saved

- Symptom: the task is in `needs_human` and `tasks.status_reason` reads `could not save the run record: <message>`.
  There is no row in `runs`, and `record.json` exists unless the write of the file itself failed.
- Cause: the failed write of the record after the run (`IRunRecordStore.SaveAsync`). `PostgresRunRecordStore` writes
  `record.json` first and the `runs` row second. A container may have run.
  `RunFinalizer` caught the exception, and `ImplementTransitions` sends a report with `SaveResult.NotSaved` to `needs_human`
  with its reason.
- Fix: check that the data root is writable and that the database is up. A `Committed` run has no workspace, because
  `RunFinalizer` deletes it before `IRunRecordStore.SaveAsync` runs, unless the delete failed, and the pipeline releases
  its git directory. `transcript.jsonl` and `stderr.log` were written during the run, so `<DataRoot>/runs/<runId>/` may still
  hold them. Only a run that archived its workspace (`AgentFailed`, `TimedOut`, `OrchestratorError`, `SecretDetected` or
  `Cancelled`, or a run whose delete failed) has an archive in `<DataRoot>/kept/<runId>.tar`. Then run `cade retry` for the
  task. The states are in [Task states](../architecture/task-states.md).

### What the startup sweep cleans up after a crash

- Symptom: after `kill -9` or a power loss, a container labelled `cade.role=agent` still runs, a folder is left in
  `<DataRoot>/workspaces/`, and a task is in `running` with a lease that has not expired yet. The next `cade worker` logs
  `Startup sweep removed <n> sandboxes and <n> run networks, archived <n> workspaces and removed <n> git directories`.
- Cause: a worker that is killed cannot hand its tasks back or remove its sandbox. The reaper of a later worker takes the
  task back when the lease runs out, which takes 60 seconds by default. The sweep runs before any slot claims a task and assumes that
  no other worker runs on the host.
- Fix: none is needed. The sweep removes every container with the label `cade.role=agent`, `cade.role=verifier` or
  `cade.role=sidecar`, removes every network with the label `cade.role=run-network`, archives every folder in
  `<DataRoot>/workspaces/` to `<DataRoot>/kept/<folder>.tar`, and deletes every git directory under `<DataRoot>/gitdirs/`
  except those that a `push_branch` action of a `delivering` or `needs_human` task still needs. For one release the sweep also removes containers with the retired `cade.role=sandbox` of an older worker. It touches no container
  without the label. A workspace folder or git directory that cannot be archived or deleted is a warning that names it, and
  the sweep goes on. A sandbox that cannot be removed fails the sweep, and so does a Docker daemon that is down. The worker
  then prints the message of the error, logs its stack trace and exits with 3, and a `CadeException` prints only its message.
  Postgres that is down fails earlier, in the migration that runs before the host starts. Npgsql's error is not a
  `CadeException`, so the worker prints its message, logs the stack trace and exits with 3. See
  [Worker](../architecture/worker.md#startup-sweep).

### A task is in `needs_human` after a failed outbox action

- Symptom: the task is in `needs_human` and `tasks.status_reason` reads `outbox action <key name> failed: <error>`, for
  example `outbox action push_branch failed: <message>`. In `outbox_actions` the action is `failed` with the same error
  in `last_error`, and the later actions of that attempt are `skipped`. An epic whose split proposal could not be posted
  shows the same with `post_comment`. The proposal is then missing on the issue, or it was posted and CADE lost the answer.
- Cause: a handler failed five times with backoffs of 10, 20, 40 and 80 seconds, or a handler threw a
  `StateChangedException`, an `UnavailableException` or a `StoredDataException`, which fails the action at once, or no
  handler exists for the type (`no handler for <key name>`), or the payload could not be read
  (`could not read the payload: <message>`). The dispatcher replaces every loaded secret in the message with `***` before
  it is stored.
- Fix: read the rows of the task with `select seq, type, status, attempts, last_error from outbox_actions where task_id =
  <id> order by seq`, and remove the cause. `cade retry <task>` moves a `needs_human` task back to `queued`, see
  [Setup](setup.md#retry-a-task). For an epic the retry runs the planner again and posts a new proposal, and CADE
  ignores `/approve` and `/reject` until the epic waits for them again. The failed rows stay as history. The git directory of the push is `<DataRoot>/gitdirs/<workspace folder>.git`,
  where the folder is the last part of the `workspace` in the payload of the push action. It stays on disk until a
  task is `delivered`, because the dispatcher releases it only then, and `IOutboxStore.WorkspacesInUseAsync` lists it for
  the startup sweep of the worker, which must keep it. See [Outbox](../architecture/outbox.md#retries-and-failure).

### A task is in `needs_human` after `/fix` or an external review

- Symptom: the owner wrote `/fix` on a pull request, or CADE started a fix round for an external review, and the task is in `needs_human`. `tasks.status_reason` reads one of these.
  - `The branch agent/<task> does not exist on the remote.`
  - `The branch agent/<task> no longer holds the last pushed commit <sha>.`
  - `pull request #<n> was merged before CADE continued it` or `pull request #<n> was closed before CADE continued it`
  - `pull request #<n> was merged while CADE worked on it` or `... was closed while CADE worked on it`
  - `outbox action push_branch failed: agent/<task> is not a fast-forward of <sha>`
- Cause: the first two are the refusals of the workspace. The branch was deleted, or somebody force pushed it so that it no
  longer holds the commit CADE pushed last (`tasks.pushed_sha`). CADE never falls back to a fresh start, because that would
  throw away the owner's commits, and it does not retry, because the same branch gives the same answer. The next two say the
  pull request finished before the run started or while it ran. The last one says the owner pushed to the branch while the
  run was going, so the push was not a fast-forward of the remote tip `<sha>`, and CADE refused it before it pushed.
- Fix: look at the pull request and the branch on GitHub. For a pull request that is open, restore or fix the branch and
  write `/retry` on the issue, or run `cade retry`, which continues from the branch as it is then, with the request of the
  `/retry` when it has text and otherwise the request of the last `/fix`. After an external review round `cade retry` and a
  `/retry` without text repeat that round with the texts of the reviewers, and a `/retry` with text replaces them. A pull request that was closed without a merge
  starts afresh from the base branch after `/retry` or `cade retry`, with a new pull request. Only a retry that comes after
  the close counts, so a retry from before it leaves the task in `needs_human` again. A `/retry` counts by the time of its
  comment and the close by the time GitHub gives, so the order does not depend on when the worker saw either. `cade retry`
  counts by the time of the command. A merged one needs no action. For a
  refused push the owner's commit is on the branch, so write `/retry`, which continues from the branch with his commit. The
  run record of a refused workspace has the outcome `branch_moved` and no agent. See [Task pipeline](../architecture/task-pipeline.md#continuing-a-pull-request) and
  [Git delivery](../architecture/git-delivery.md#continued-pull-requests).

### An action failed with "Comment refused"

- Symptom: an `outbox_actions` row of type `post_comment` is `failed` after one attempt, and `last_error` reads
  `Comment refused, it contains <label>.`, `Comment refused, it contains a CADE marker.` or
  `Comment refused, it has <n> bytes.` Nothing was posted. When the action
  belongs to a task in `delivering`, or is the split proposal of an epic, the task is in `needs_human` with the reason
  `outbox action post_comment failed: <error>`.
- Cause: the handler checks every comment body before it posts. A body that holds the value of a loaded secret, or the
  text `sk-ant-`, is refused, and the label in the message names the secret key or `Anthropic key prefix`, never the value.
  A body that holds the text `<!-- cade` is refused with `it contains a CADE marker`, which is not a secret. The
  handler appends its own marker to every comment, and a body that carries another one could make a later action find
  this comment and skip its own post. A body over 60 000 bytes of UTF-8 is refused too. The dispatcher does not retry a refused action, because the same
  body would be refused again.
- Fix: find where the text came from with `select payload from outbox_actions where id = <id>`, remove the secret, the
  `<!-- cade` text or the excess length at its source, and let a new action carry it. The refused row stays as history. See
  [Outbox](../architecture/outbox.md#handlers).

### A task is in `needs_human` after verification or review

- Symptom: the task is in `needs_human` and `tasks.status_reason` holds one of the reasons below, and no row exists in
  `outbox_actions` for the attempt.
- Cause: the table names the reason, its cause and where the details are. The details of a verification live in
  `runs.result` under `verification` for the head run, which is the implement run or the last fix run, and the verdict
  lives in `runs.result` under `verdict` for the review run.

| Reason starts with | Cause | Look at |
|---|---|---|
| `verification failed after 2 fix rounds: <rung>: <summary>` | a rung still failed after two fix runs | `select id, result->'verification' from runs where task_id = <id> order by started_at` |
| `change is over the size limit after a fix round, split the task` | the size round did not make the change small enough | the summary names the exceeded values. For an issue task the failure report names the epic that CADE filed. Add the label `agent` to that epic to have it split, or close it. For a file task split the task into smaller tasks |
| `reviewer requested changes after 2 fix rounds` | the reviewer still asked for changes after two fix runs. The first reason follows | `result->'verdict'->'reasons'` of the last review run |
| `review <n> failed (...)` or `review <n> timed out` | the review run did not give a valid verdict, it failed or it timed out. No fix round was spent | the record of the run `<task>-<yyyyMMddHHmmss>-review-<n>`, see [Run records](../architecture/run-records.md) |
| `the review diff is over 60000 bytes, CADE did not ask the reviewer` | the text of the diff for the reviewer was longer than `ReviewDiff.MaxBytes` and had to be cut, so CADE did not ask the reviewer for a verdict on code it would not see. No review run exists. Nothing of the attempt is kept. The workspace of the committed run is discarded, the git directory is deleted when the task goes to `needs_human` and no `push_branch` is written, so the change cannot be inspected | `tasks.status_reason`, and for an issue task the failure report on the issue. Split the work into smaller tasks. For an issue task reply `/retry` with a hint that names a smaller part of the work, because a hint is added to the stored task and editing the issue does not change it. For a file task enqueue the smaller tasks with `cade enqueue` |
| `fix round <n> made no changes`, `failed`, `timed out` | the fix run did not commit | the record of the run `<task>-<yyyyMMddHHmmss>-fix-<n>`. A failed fix run keeps an archive of its workspace |
| `orchestrator error: <message>` | an exception after the agent started, for example a check container that could not start, or a pending scenarios file that does not parse at the base commit | the worker log. No fix round was spent |
| `orchestrator error in review <n>` or `orchestrator error in fix round <n>` | the run ended with an orchestrator error, for example a workspace that could not be created | the first error of the run record, see [Run records](../architecture/run-records.md) |
| `orchestrator error before review <n>` or `before fix round <n>` | the prompt of the run was rejected, for example over 120000 bytes | the message names the limit |

- Fix: remove the cause and run `cade retry <task>`, see [Setup](setup.md#retry-a-task). The retry starts a new attempt
  with a new implement run, and the two fix rounds start again. The ladder is in
  [Verification ladder](../architecture/verification-ladder.md#how-the-stages-drive-the-ladder).

### An issue holds a failure report

- Symptom: the issue of a task in `needs_human` has a comment that starts with `CADE stopped working on this task and needs
  you.` and the label `agent:awaiting-owner`.
- Cause: the issue poller writes one report for each waiting period of a task in `needs_human`, see
  [Intake](../architecture/intake.md#failure-reports). The comment holds, in this order, the state reason of the task in a
  fenced block, for each failed check the name of the rung and a fenced block with its summary and details, the reasons of the
  reviewer when the last verdict requested changes, every problem of the split when the planner returned an invalid one, the
  ids of the runs of the attempt in inline code, the proposed epic when CADE filed one for the task, and the line that names
  the reply. A task that was parked because a task it depends on was closed has no run, so its report holds the
  reason and the closing line only. Every fenced part is cut to 8 KiB, and the whole comment stays under 60 000 bytes. When the evidence is too large for that, it is left out and the reason is cut instead, and the closing line stays.
- Where the full output lives: the details of a failed check are the tail of the output that the verification report
  stored, so the rest is on disk. `select id, result->'verification'->>'verifierRun' from runs where task_id = <id> order by
  started_at` gives the verifier run, and `<DataRoot>/runs/<verifier run id>/transcript.jsonl` holds the output of every
  check. The agent's own output is in `<DataRoot>/runs/<run id>/` for each run id of the comment, see
  [Run records](../architecture/run-records.md#files-of-a-run).
- Fix: remove the cause and reply `/retry` on the issue. The issue poller applies the reply on its next pass when the
  repository is listed in `Cade:Intake:Repositories`. `cade retry <task>` does the same from the command line, see
  [Setup](setup.md#retry-a-task).
- No report appears: look in the worker log for `Intake of issue <number> of <repository> failed`. A stored result document
  that no longer passes the domain checks, such as a verdict that requests changes without a reason, is logged and the
  report is written from the reason alone, so a report without evidence is the sign of it. Another failure, such as a lost
  connection, keeps the report back and the poller tries again at every pass. A report that was written but not posted failed in the outbox, see
  [A task is in `needs_human` after a failed outbox action](#a-task-is-in-needs_human-after-a-failed-outbox-action) and
  [An action failed with "Comment refused"](#an-action-failed-with-comment-refused).

## Configuration and tests

### A command exits with 3 before anything runs

- Symptom: exit code 3, a message on stderr and no container, run directory or record. An error that the operator can fix
  prints one line and no stack trace.
- Cause: an input check failed, and the message names the cause. A configuration problem is found first, before the
  command reads the task file. Every retired flat key such as `Cade__MaxBudgetUsd` prints its own line with the new name
  `Cade__Agent__MaxBudgetUsd`. A bad value prints the key and the rule, for example `Cade:Agent:MaxTurns must be at
  least 1.`, and a value of the wrong type prints `Failed to convert configuration value ...`. A malformed or unreadable
  `appsettings.json` prints its path. For `cade enqueue`, an invalid task file, a task file that does not exist or cannot
  be read (`Task file '<path>' does not exist.`), an invalid repository name or base branch, and a harness that
  cannot be read give the same symptom. The harness check means a missing prompt template (`task.md`, `fix.md`, `continue.md`, `review.md`, `plan.md`, `sweep.md` or `triage.md`),
  `projects.json`, project `CLAUDE.md`, project `review-skill.md` or `plan-skill.md`, project `verifiers.json` or project `policy.json`
  (`Harness file '<path>' does not exist.`), a `projects.json`, `policy.json`, `verifiers.json` or `sidecars.json` that
  breaks a rule (`Harness file '<path>' is invalid, <rule>.`), a project `review-skill.md`, `plan-skill.md` or `sweep-skill.md` that holds only white space
  (`Harness file '<path>' is invalid, it holds no text.`), and a repository that `projects.json` does not list
  (`Repository '<owner/name>' has no project in harness/projects.json.`). The rules are in
  [Harness](../architecture/harness.md#router) and
  [Verification ladder](../architecture/verification-ladder.md#project-files). A task id of the form
  `<project>-issue-<number>` is refused with `Task id '<id>' is reserved for issue tasks.` An
  unknown dependency and a `feature` task without a `spec` dependency are refused by the queue and print the same way.
  A database password file that does not exist (`Secrets file '<path>' does not exist.`), is unreadable (`Secrets file
  '<path>' cannot be read: <message>.`) or is open to the group or others stops every command that opens the database. A missing secrets file, a missing git `user.name` or
  `user.email` and a sandbox image that is not built (`Sandbox image '<reference>' is not built. Run
  scripts/build-sandbox-image.sh.`) do not stop a command. They fail the preparation of an attempt. After a missing
  secrets file or git identity the task is queued again after 60 seconds with `orchestrator error before the agent:
  <message>` as its reason. After a sandbox image that is not built the task goes to `needs_human` at once with the
  message as its reason.
- Fix: rename the variable or correct the value, or fix the input that the message names. The keys and rules are in
  [Configuration](configuration.md#validation), and the retired keys are in
  [Configuration](configuration.md#retired-keys).

### An issue with the start label gets no task

- Symptom: an issue of the owner that carries the label `agent` gets no task and no comment, pass after pass. The worker
  log on stderr shows `Intake of <repository> skipped, harness file problem: <message>` once per poll, which runs every
  `Cade:Intake:PollSeconds`, 60 seconds by default.
- Cause: before it takes the new issues of a repository, the issue poller runs the harness preflight. It reads
  `harness/projects.json` and, when the repository has a project, every harness file of that project and every prompt
  template, the files that a run of the task would read. A file that is missing or breaks a rule stops the preflight with
  the message that `cade enqueue` prints for the same file, see
  [A command exits with 3 before anything runs](#a-command-exits-with-3-before-anything-runs). The poller logs it
  redacted and takes no new issue of that repository in that pass. The issue gets no comment, because the fault is in the
  operator's harness and not in the issue. The closures, failure reports, label repairs and commands of the tasks of the
  repository still run. A harness file that exists but cannot be read, for example for lack of permission, is logged as
  `Intake of <repository> failed: <message>` instead, and the whole repository waits for the next pass. See
  [Intake](../architecture/intake.md#harness-preflight).
- Fix: correct the file that the message names. The next pass after the fix picks the issue up. A repository that
  `projects.json` does not list is not this case, because each of its issues gets a comment that says so.

### A changed password file does not change the database

- Symptom: after `postgres.env` was edited or replaced, every connection fails with SQL state `28P01`,
  `password authentication failed`, and `scripts/preflight.sh` still prints `ok postgres env key`.
- Cause: the Postgres image reads `POSTGRES_PASSWORD` only when it creates the data directory in the volume
  `cade-pgdata`. A volume that exists keeps the password it was created with, and the preflight checks the file, not
  the database.
- Fix: put the old password back in the file, or give the database the new one. To keep the data, run
  `docker exec -it cade-postgres psql -U cade -d cade`, type `\password cade` and enter the password from the file at the
  prompt. The local socket in the container needs no password, and nothing reaches the command line. To drop the data,
  run `docker rm -f cade-postgres` and `docker volume rm cade-pgdata`, then `docker compose -f deploy/compose.yaml up -d --wait`
  creates the database again with the file's password. Do not use `docker compose down -v` for this, because it also
  deletes the proxy log volume.

### Test and git output is in Polish

- Symptom: the PC runs with `LANG=pl_PL.UTF-8`, so `dotnet test` prints `suma: 5, zakończone powodzeniem: 5,
  niepowodzeniem: 0, pominięto: 0` and git prints Polish messages. Expected English output does not match.
- Fix: judge a step by the exit code and the test counts, not by the wording. The locale is not changed for
  `dotnet test`, so a culture bug shows up in the tests. Text that CADE passes on, such as `--max-turns` and
  `--max-budget-usd`, is formatted with `CultureInfo.InvariantCulture`
  (`ClaudeCodeCli.BuildCommand`).

### Build error CA1416 on the file mode calls

- Symptom: `File.GetUnixFileMode` and `File.SetUnixFileMode` raise CA1416 (not supported on Windows), and
  `TreatWarningsAsErrors` in `Directory.Build.props` makes the build fail.
- Fix: `SecretsFileStore.Read` checks `StorageLayout.HasUnixFileModes` before it reads the mode
  (`src/Cade.Adapters.Local/Secrets/SecretsFileStore.cs`). That property carries
  `[UnsupportedOSPlatformGuard("windows")]` (`src/Cade.Adapters.Local/Storage/StorageLayout.cs`), so the analyzer
  accepts the mode calls behind it. The test classes that use Unix modes carry
  `[SupportedOSPlatform("linux")]` (`tests/Cade.Tests/Adapters/Local/Secrets/SecretsFileStoreTests.cs`).

### The parser throws on a valid line with an escaped lone surrogate

- Symptom: found in review. `StreamJsonParser.Parse` threw `InvalidOperationException` for valid JSON with an escaped
  lone surrogate in a string, instead of returning no events.
- Fix: `Parse` catches `JsonException` only, and its DTOs read a string value that holds a lone surrogate as absent
  (`src/Cade.Adapters.ClaudeCode/StreamJson/StreamJsonParser.cs`). The tests have lone surrogate cases in values and in property
  names.

## Real runs

### Preflight rejects a secrets file the worker accepts

- Symptom: with `CLAUDE_CODE_OAUTH_TOKEN = "<token>"` (spaces around `=`, quoted value) in a file with mode `700`,
  `scripts/preflight.sh` printed `FAIL secrets file` and `FAIL secrets keys` while the worker loaded the file without error.
- Cause: the script accepted only mode `600` or `400` and matched keys with a `grep` pattern that wanted `KEY=` at
  the start of the line, while `SecretsFileStore` rejects only group or other bits and `SecretsFileParser` trims and unquotes.
- Fix: `scripts/lib/secrets.sh` holds `read_secret`, `repeated_secret_key` and `is_private_file`, which follow
  `SecretsFileParser.Parse` and `SecretsFileStore.Read`. `scripts/preflight.sh` uses all three, and
  `scripts/scan-transcript.sh` uses `read_secret` and `repeated_secret_key`.
  The same file now gives `ok` from the preflight and a normal load in the worker.

### Preflight fails on `secrets file` and `secrets keys`

- Symptom: `scripts/preflight.sh` prints `FAIL secrets file` and `FAIL secrets keys`, because the file does not exist.
  A file with a group or other permission bit prints `FAIL secrets file` with its mode, and a key that is missing or
  empty prints `FAIL secrets keys` with the key name. A registered key that is set on more than one
  line prints `FAIL secrets keys: <KEY> is set more than once`. Any other repeated key prints
  `FAIL secrets keys: lines <first> and <repeat> set the same key`. The worker rejects such a file too.
- Fix: create the secrets file with mode 600 and the two keys, each on one line, as described in [Setup](setup.md#secrets),
  then run the preflight again. Ten `ok` lines mean the PC is ready.

### The two concurrent runs did not overlap

- Symptom: runs C and D ended in `NoChanges` with different sessions, but run C had ended 25 seconds before run D
  started.
- Cause: the plan used a 30 second gap, and a real run of this kind takes about 5 seconds.
- Fix: rerun with a gap of 3 seconds and read the overlap from the `written_at` fields of the two transcripts. The
  overlap was about 0.4 s.

### The budget test shows no cap at 0.01 USD

- Symptom: a rerun of `list-dotnet-projects.md` with `Cade__Agent__MaxBudgetUsd=0.01` would end in `success`, which reads as
  a cap that does not work.
- Cause: the cached rerun of that task had cost 0.0091 USD, under the cap.
- Fix: use `Cade__Agent__MaxBudgetUsd=0.001`. The run then ends with `error_max_budget_usd`, `AgentFailed` and exit code 1.

### `npm ci` warns that install scripts are not approved

- Symptom: `npm warn install-scripts   msgpackr-extract@3.0.4 (install: node-gyp-build-optional-packages)` and a hint
  to run `npm install-scripts approve <pkg>`.
- Fix: none needed so far, because `npm ci` and `npm run build` completed. Stage 1 decides the policy for install
  scripts of target projects.

### Restore prints `An issue was encountered verifying workloads`

- Symptom: the line appears during `dotnet restore` in the sandbox.
- Fix: none needed so far, because restore and build succeeded. The cause was not investigated.

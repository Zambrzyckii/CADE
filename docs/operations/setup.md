# Setup

This page lists what the PC needs before CADE stage 0 can run, how the owner creates the two secrets and the
database password, and how to check everything with `scripts/preflight.sh`.

## What the PC needs

| Requirement | Check |
|---|---|
| Docker daemon and the compose plugin | `docker info` and `docker compose version` |
| .NET 10 SDK | `dotnet --list-sdks` lists a version that starts with `10.` |
| Global git identity | `git config --global user.name` and `git config --global user.email` are set |
| GitHub CLI login | `gh auth status` succeeds |
| 20 GB free disk | On the filesystem that holds the data root `~/.local/share/cade` (or `$XDG_DATA_HOME/cade`) |

## Secrets

CADE reads two secrets from `~/.config/cade/secrets.env` (or `$XDG_CONFIG_HOME/cade/secrets.env`).
`scripts/preflight.sh` and `scripts/scan-transcript.sh` open the file and never print a value. Do not paste a token into a chat, a command line or a commit. The file is outside the repository, which is public and must hold no secrets.

1. Run `claude setup-token`. Store the token in the file as `CLAUDE_CODE_OAUTH_TOKEN=<token>`.
2. Create a fine-grained personal access token on GitHub. Limit it to the repository `Zambrzyckii/Claushh` and
   set the permissions Contents and Pull requests to read and write. The expiry is your choice, 90 days is
   suggested. Store the token in the same file as `CADE_GITHUB_TOKEN=<token>`.
3. Restrict the file with `chmod 600 ~/.config/cade/secrets.env`.

To create the file without a token passing through the shell, run `mkdir -p ~/.config/cade`, then
`install -m 600 /dev/null ~/.config/cade/secrets.env`, then open it in an editor and type the two lines.

## Preflight

Run the check from the repository root.

```bash
scripts/preflight.sh
```

It prints one line per check, in this order, and exits with 1 if any check failed. When the PC is ready the
output is this.

```
ok docker
ok docker compose
ok dotnet 10 sdk
ok git identity
ok gh auth
ok disk
ok secrets file
ok secrets keys
ok postgres env file
ok postgres env key
```

A failing check prints `FAIL <check>: <reason>`. The script reads the secrets file and the data root from the same
settings as the worker, so `Cade__Storage__SecretsFile`, `Cade__Storage__PostgresEnvFile` and `Cade__Storage__DataRoot`
also move the preflight, see [Configuration](configuration.md#paths).

| Check | Passes when |
|---|---|
| `docker` | `docker info` exits 0 |
| `docker compose` | `docker compose version` exits 0 |
| `dotnet 10 sdk` | `dotnet --list-sdks` has a line that starts with `10.` |
| `git identity` | the global `user.name` and `user.email` are both non-empty |
| `gh auth` | `gh auth status` exits 0 |
| `disk` | at least 20 GB are free on the filesystem of the data root, measured on its nearest existing ancestor |
| `secrets file` | the file exists and its mode has no group bit and no other bit, so `600`, `400` and `700` pass and `640` fails |
| `secrets keys` | `CLAUDE_CODE_OAUTH_TOKEN` and `CADE_GITHUB_TOKEN` each have a non-empty value and no key is set on more than one line, read with the rules in [Configuration](configuration.md#secrets-file). A repeated registered key prints `FAIL secrets keys: <KEY> is set more than once`, and any other repeated key prints `FAIL secrets keys: lines <first> and <repeat> set the same key`, as the worker rejects such a file too |
| `postgres env file` | the database password file exists and its mode has no group bit and no other bit |
| `postgres env key` | `POSTGRES_PASSWORD` has a non-empty value and no key of the file is set on more than one line. A repeated `POSTGRES_PASSWORD` prints `FAIL postgres env key: POSTGRES_PASSWORD is set more than once`, and any other repeated key prints `FAIL postgres env key: lines <first> and <repeat> set the same key` |

## Database

CADE keeps its state in Postgres, which runs as the compose service `cade-postgres`. Compose reads the database
password from `~/.config/cade/postgres.env` (or `$XDG_CONFIG_HOME/cade/postgres.env`), and every `docker compose up`
fails with `env file ... not found` while the file is missing. Create it before the next section. The `printf` line
writes a random password and prints nothing.

```bash
mkdir -p ~/.config/cade
printf 'POSTGRES_PASSWORD=%s\n' "$(openssl rand -hex 24)" > ~/.config/cade/postgres.env
chmod 600 ~/.config/cade/postgres.env
```

The file holds one line, `POSTGRES_PASSWORD=<random>`. Do not paste the password into a chat, a command line or a
commit. `scripts/preflight.sh` checks that the file exists, is private and holds the key, and never prints the value.
The password is read when Postgres first creates its data directory, so changing the file later does not change the
database, see [Troubleshooting](troubleshooting.md#a-changed-password-file-does-not-change-the-database). What the
service holds, the schema and the migrations are in [Database](../architecture/database.md).

## Start the proxy and the database

The sandbox network `cade-sandbox` has no route out and no IPv4 address on the host, and the proxy `cade-proxy` is the
only way through. The database `cade-postgres` sits on its own network `cade-db` and is published only on
`127.0.0.1:55432`. Start both services from the repository root and then run the check.

```bash
docker compose -f deploy/compose.yaml up -d --wait
scripts/check-egress.sh
```

The first start pulls `ubuntu/squid:7.2-26.04_stable` and `postgres:17.11`. `--wait` returns when both services are
healthy and exits non-zero when one is not. Both services restart on their own after a reboot or a crash, unless you
stopped them. The check pulls `curlimages/curl:8.24.0` when it is
missing locally, and prints `cannot pull curlimages/curl:8.24.0` on stderr and exits 1 when that fails. The check
waits for the proxy to answer, for about 30 seconds and up to about 40 when a probe is still running at the
deadline. It then prints one line per probe and exits 1 unless the output is this.

```
allowed https://api.anthropic.com
allowed https://registry.npmjs.org
blocked https://example.com
blocked https://example.com (no proxy)
blocked https://1.1.1.1 (no proxy)
blocked host bridge
blocked cade-postgres from the sandbox
```

The last line is `error cade-postgres from the sandbox` followed by the reason when the database is not running,
because a missing container must never read as blocked.

Leave both services running, because later steps start their sandboxes on `cade-sandbox`. Stop
them with `docker compose -f deploy/compose.yaml stop`. Do not use `down -v`, which deletes the access log volume and
the database volume. What the proxy allows and how to read its log is in [Egress proxy](../architecture/egress-proxy.md).

## Task file

A task is one markdown file, and its name without `.md` is the task id. The id is lowercase words joined by `-`. The
first line is the title, which has 3 to 8 words, starts with an uppercase letter and has no period at the end. Five
sections are read, and `## Goal`, `## Acceptance criteria` and `## Kind` are required.

```markdown
# Add a health check endpoint

## Goal
Expose `/health` so the load balancer can probe the service.

## Acceptance criteria
- `GET /health` answers 200 with the body `ok`.

## Kind
feature

## Parent
add-monitoring-plan

## Depends on
- add-health-spec
- add-liveness-flag
```

`## Kind` holds one of `spec`, `feature`, `fix` and `chore`. `## Parent` holds one task id and `## Depends on` holds one
`- <task id>` line per dependency. A task may not depend on itself, list a dependency twice, or depend on its parent.
`run-once` checks these sections and otherwise ignores them. A file that breaks a rule makes the command exit with 3 and
print the rule, see [Run records](../architecture/run-records.md#task-file). A `feature` task lists its `spec` task
under `## Depends on`, which is why the example above names `add-health-spec`.
## Run one task

A run needs the pieces from the sections above. That means a passing `scripts/preflight.sh`, the images
`cade/sandbox:2.1.340` (`scripts/build-sandbox-image.sh`), a running proxy, and the secrets file. Run the command from
the repository root, because `HarnessPath` is `harness` and is resolved against the current directory.

```bash
dotnet run --project src/Cade.Worker -- run-once --repo Zambrzyckii/Claushh --task tasks/add-health-endpoint.md --base main
```

Write the task file first, from the example in the section "Task file", and save it as `tasks/add-health-endpoint.md`.
All three options are required. Any other form prints `usage: cade run-once --repo <owner/name> --task <file> --base <branch>`
on stderr and exits with 2. The task id is the file name without `.md`, so this run pushes the branch
`agent/add-health-endpoint`. The project instructions come from `harness/projects/claushh/CLAUDE.md`, because the
project is the repository name in lower case.

The task changes a file, so the run ends with a pull request. The command prints these lines on stdout, and the second
one only when a pull request exists. A task that changes nothing, such as one that asks for something the repository already has, ends with
`outcome: NoChanges`, no pull request line and no push.

```
outcome: PullRequestOpened
pull request: https://github.com/Zambrzyckii/Claushh/pull/1
record: /home/<user>/.local/share/cade/runs/add-health-endpoint-20261210120000/record.json
```

| Exit code | Meaning |
|---|---|
| 0 | `PullRequestOpened` or `NoChanges` |
| 1 | `AgentFailed`, `TimedOut`, `OrchestratorError`, `SecretDetected` or `Cancelled`, see [Overview](../architecture/overview.md) for each |
| 2 | The options are missing, repeated or unknown |
| 3 | An exception stopped the command, and its message is on stderr. Either an input check failed and nothing ran (the secrets file, the task file, the repository name, the harness files, which must sit in a git repository with a commit that contains them, the git `user.name` and `user.email`, Docker not naming the image, a configuration key that is retired, malformed or invalid, or an unreadable `appsettings.json`), or `IRunRecordStore.SaveAsync` failed after the run started, so a container may have run, a pull request may exist and `record.json` is missing |

Ctrl+C, SIGTERM and SIGQUIT cancel the run. A cancel during the input checks (the image id) exits with 3 and writes no
record. After that the run checks for a cancel before each step, and the agent stops when it comes. The mirror fetch,
the clone and the push observe the cancel while data is transferred, and each checks it before it starts. A cancel
during the pull request request stops the wait for GitHub's answer. The command removes the container
`cade-run-<runId>` if one exists, archives the workspace and writes a record with `Cancelled` and no error text,
then exits with 1. The commit and the secret
scan take no token, so a cancel during them takes effect before the next step. A run that has already ended as
`TimedOut`, `AgentFailed`, `NoChanges` or `SecretDetected` when the cancel arrives keeps that outcome. A cancel while
the run waits for GitHub to answer the pull request request ends as `Cancelled` with the `agent/` branch already pushed.
The request may already have reached GitHub, so check the repository for a pull request on the branch. A worker that a
script starts in the background ignores SIGINT and SIGQUIT, so stop it with SIGTERM. SIGKILL cannot be handled, and after it the container keeps running until you remove
it with `docker rm -f cade-run-<runId>`. The same cases are in the failure modes table of
[Overview](../architecture/overview.md).

The run directory is `<DataRoot>/runs/<runId>/`, by default `~/.local/share/cade/runs/<runId>/`. It holds `record.json`,
`transcript.jsonl` and `stderr.log`, described in [Run records](../architecture/run-records.md). The record is missing
only when `IRunRecordStore.SaveAsync` itself fails, which exits with 3. A run that ends in `AgentFailed`, `TimedOut`,
`SecretDetected` or `Cancelled` archives its workspace to `<DataRoot>/kept/<runId>.tar`, so you can look at what the
agent left. An `OrchestratorError` archives it only when the workspace already existed, so a failed mirror fetch or
clone leaves none. A run that ended in `PullRequestOpened` or `NoChanges` deletes its workspace, and when that delete
fails the outcome stays and the leftover workspace is archived like the others. The worker deletes the git directory
`<DataRoot>/gitdirs/<runId>.git` of every run when the run ends. If the archive itself fails, the folder stays in
`<DataRoot>/workspaces/<runId>/` and `error` of `record.json` says `could not archive the workspace: <message>`.

List an archive with `tar -tf <DataRoot>/kept/<runId>.tar` and read single files with `tar -xOf <archive> <path>`. Never
run git in an extracted archive, and never open the extracted folder in an IDE or a shell prompt that runs git, at the
root or in any folder. The agent wrote the files there, and it can leave a `.git` or a bare repository layout (`HEAD`,
`objects/`, `refs/` and `config`) that host git discovers and reads. A `core.fsmonitor`, `core.pager` or hook in its
config would run on your machine, where the secrets file is readable. Inspect the files with a plain viewer and delete
the extracted folder when you are done. The worker itself never opens that `.git`, because it commits, scans and
pushes through its own git directory.

To check a transcript for a token before you publish it, run `scripts/scan-transcript.sh <file>`. It reads the secrets
file with the rules of the worker and honours `Cade__Storage__SecretsFile`. It does not check the file mode, so it also
reads a file with a group or other permission bit, which the worker rejects. Two more inputs are read differently, a
lone carriage return inside a line and whitespace outside ASCII, see [Configuration](configuration.md#secrets-file). It
prints `secret found: <KEY>` or `secret found: sk-ant- pattern` and exits with 1, and it prints `clean <file>` and
exits with 0 otherwise. Each of these cases exits with 2 and prints its message on stderr.

| Case | Message |
|---|---|
| A wrong number of arguments | the usage line |
| The transcript does not exist | `file <path> does not exist` |
| The transcript exists and cannot be read | `cannot read <path>`, and the scan never reports such a file as clean |
| The secrets file does not exist | `secrets file <path> does not exist`, which names only the path |
| A key is missing or has an empty value | `secrets file <path> has no value for <KEY>` |
| `CLAUDE_CODE_OAUTH_TOKEN` or `CADE_GITHUB_TOKEN` is set on more than one line | `secrets file <path> sets <KEY> more than once` |
| Any other key is set on more than one line | `secrets file <path> sets the same key on lines <first> and <repeat>` |

It never prints a value.

To measure the memory of a sandbox, start `scripts/sample-memory.sh <output-file> [container-name]` before the run.
It empties the output file first and exits 1 at once when the file cannot be written. It then waits up to 120
seconds for a container labelled `cade.role=sandbox` and reads `memory.peak` and the `oom_kill` count of its
cgroup every second until the container is gone. When more than one sandbox container is running and no name is given,
the script exits 1 and names them. The container name selects one of them. A wrong number of arguments prints the usage line and
exits 2. The script writes one line,
`peak_bytes=<n> peak_mib=<n> oom_kill=<n> container=<name>`, to the output file. A non-zero `oom_kill` is the signal
that the memory limit was hit. With `Init = true` the kernel usually kills the largest process of the container and
not the whole container, so the exit code 137 is not a reliable signal. The script reads the cgroup v2 files under
`/sys/fs/cgroup/system.slice/docker-<container id>.scope/`, which is the layout of the systemd cgroup driver.

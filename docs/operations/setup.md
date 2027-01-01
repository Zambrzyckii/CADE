# Setup

This page lists what the PC needs before the CADE worker can run, how the owner creates the two secrets and the
database password, how to check everything with `scripts/preflight.sh`, and how to run the worker, enqueue a task,
retry a task and stop the worker. It also shows how to build and start the panel, how to run the worker and the panel
as services, how to open the panel of another machine, how to upgrade an installation and how to go back to an older
worker.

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
   suggested. Store the token in the same file as `CADE_GITHUB_TOKEN=<token>`. Intake also needs the permission Issues,
   see [Enable intake for a repository](#enable-intake-for-a-repository).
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

The network of each run has no route out and no IPv4 address on the host, and the proxy `cade-proxy` is the
only way through. The worker creates a run network and attaches the proxy to it for the length of the run. The database `cade-postgres` sits on its own network `cade-db` and is published only on
`127.0.0.1:55432`. Start both services from the repository root and then run the check.

```bash
docker compose -f deploy/compose.yaml up -d --wait
scripts/check-egress.sh
```

The first start pulls `ubuntu/squid:7.2-26.04_stable` and `postgres:17.11`. `--wait` returns when both services are
healthy and exits non-zero when one is not. Both services restart on their own after a reboot or a crash, unless you
stopped them. The check pulls `curlimages/curl:8.24.0` when it is
missing locally, and prints `check-egress.sh: cannot pull curlimages/curl:8.24.0` on stderr and exits 1 when that fails. The check
waits for the proxy to answer, for about 30 seconds and up to about 40 when a probe is still running at the
deadline. It then prints one line per probe and exits 1 when a line starts with `FAIL`. Without a container of the
[run event broker](#the-run-event-broker) a passing run prints this.

```
ok https://api.anthropic.com allowed
ok https://registry.npmjs.org allowed
ok https://example.com blocked
ok https://example.com (no proxy) blocked
ok https://1.1.1.1 (no proxy) blocked
ok host bridge blocked
ok cade-postgres from the sandbox blocked
```

When the container of the broker exists, `ok cade-kafka from the sandbox blocked` is added at the end. A running
[panel](../architecture/panel.md) adds `ok cade-panel on the loopback address only blocked` after it. The line of the
database is `FAIL cade-postgres from the sandbox: error (<reason>), expected blocked` when the database is not running,
because a missing container must never read as blocked.

The check creates its own probe network, `cade-run-egress-check-<pid>`, attaches `cade-proxy` to it and removes it when
it ends. It prints `check-egress.sh: cannot create <network>, is cade-proxy running?` and exits 1 when the proxy container does not exist.

Leave both services running, because later steps attach `cade-proxy` to the network of each run. Stop
them with `docker compose -f deploy/compose.yaml stop`. Do not use `down -v`, which deletes the access log volume and
the database volume. What the proxy allows and how to read its log is in [Egress proxy](../architecture/egress-proxy.md).

## Telemetry

The worker describes its work as spans and metrics, see [Telemetry](../architecture/telemetry.md). The export over OTLP
and the store of spans are both off by default. To switch one or both on, start the worker with their variables in its
environment.

```bash
export Cade__Telemetry__OtlpEndpoint=http://127.0.0.1:4317
export Cade__Spans__RetentionDays=30
dotnet run --project src/Cade.Worker -- worker
```

`Cade__Telemetry__OtlpEndpoint` is the address of a backend that receives OTLP over gRPC, and the one above is an
example. Spans and metrics are sent there. With `Cade__Spans__RetentionDays` above 0 the finished spans are kept in the
table `spans` of Postgres, and rows older than that many days are deleted, see
[Where a span goes](../architecture/telemetry.md#where-a-span-goes). The store needs no endpoint.

To switch either off, remove its variable from the environment of the worker and restart the worker. With the store off
the rows that `spans` already holds stay.

## The run event broker

A Kafka broker takes the run events of the worker, see [Run events](../architecture/run-events.md#the-broker). It is
optional, and the `docker compose up` of [Start the proxy and the database](#start-the-proxy-and-the-database) does not
start it. Start it from the repository root.

```bash
docker compose -f deploy/compose.yaml --profile view up -d --wait cade-kafka
```

The first start pulls `apache/kafka:4.4.0`. The broker restarts on its own after a reboot or a crash, unless you stopped
it. It listens on `127.0.0.1:9092` only and asks for no login. The worker publishes nothing by default, so start it with
the address of the broker in its environment.

```bash
export Cade__Kafka__BootstrapServers=127.0.0.1:9092
dotnet run --project src/Cade.Worker -- worker
```

To switch the run events off, remove `Cade__Kafka__BootstrapServers` from the environment of the worker, restart the
worker and remove the container.

```bash
docker compose -f deploy/compose.yaml --profile view rm --stop --force cade-kafka
```

Remove the container and do not only stop it, because `scripts/check-egress.sh` probes every `cade-kafka` container that
exists and fails for one that is not running. The command keeps the volume `cade-kafka-data`.

## The panel

The [panel](../architecture/panel.md) is a second process that shows the work of CADE and takes your commands, your
stops, your actions on an issue or a pull request, such as a merge, and your
[settings of the agents](#the-settings-of-the-agents). It holds no token and never calls GitHub. It
changes GitHub only through an outbox action that the worker carries out. It listens on `127.0.0.1:18080` and needs the
database of [Start the proxy and the database](#start-the-proxy-and-the-database). Its client is built with Node and
npm, and CI uses Node 26. Build the client from the repository root.

```bash
(cd src/Cade.Panel/Client && npm ci && npm run build)
```

Then start the panel with the folder of that build in `Cade:Panel:ClientRoot`. A relative path would start next to the
executable, so give the full path. Leave out the second line when no [broker](#the-run-event-broker) runs, and the panel
then shows no live events.

```bash
export Cade__Panel__ClientRoot="$PWD/src/Cade.Panel/Client/dist/cade-panel/browser"
export Cade__Kafka__BootstrapServers=127.0.0.1:9092
dotnet run --project src/Cade.Panel
```

Open `http://127.0.0.1:18080` in a browser on the same PC. The panel looks for the client folder once at its start, so
restart it after the first build of the client. A later build shows when you reload the page.

`dotnet publish src/Cade.Panel -c Release -o <folder>` builds the client itself and puts it into `wwwroot`, so the
published `<folder>/Cade.Panel` needs no `Cade:Panel:ClientRoot`.

### The page Repositories

The page Repositories shows the issues and pull requests of the repositories that intake reads, see
[Enable intake for a repository](#enable-intake-for-a-repository). The worker copies them into the database, see
[Repository copy](../architecture/repository-copy.md). The copy is off at first. To switch it on, add its variable to the
environment of the worker and restart the worker.

```bash
export Cade__RepositoryCopy__PollSeconds=60
```

`Cade:RepositoryCopy:PollSeconds` is the wait after each pass, 0 or from 30 to 3600. With 60 a watched repository costs
about 122 requests an hour for its lists and labels while each list fits in one page of 100. Each open pull request of
your account costs 12 more an hour for its checks, or 120 while a check of it runs and for ten minutes after it changed,
see [What it costs](../architecture/repository-copy.md#what-it-costs).

For a private repository the token also needs the permission "Commit statuses" set to read. The worker reads both the
check runs and the commit statuses of a commit. The panel offers no merge where the worker cannot read the checks, so
merge such a pull request on GitHub.

## The settings of the agents

Each of the five agent roles has a model, an effort level, a number of turns, a budget and a time limit. The roles are
the writer, the reviewer, the planner, the night sweep and the triage. You change these values on the page Settings of
the [panel](#the-panel), which the gear of the top bar opens. Set the values of each agent you want to change and press
"Save changes". The page shows the values once the worker was started on the same database.

A change holds for the next run of that role that the worker starts. A run that works keeps the values it started with.

The panel refuses a value that breaks [the rule](../architecture/role-settings.md#the-rule) and says which one. A save
with a refused value stores nothing.

| Value | What the panel takes |
|---|---|
| Model | a model of the list, or the model that the file of the worker gives the role |
| Effort | `low`, `medium`, `high`, `xhigh` or `max` |
| Turns | a whole number of at least 1 |
| Budget | above 0 and at most 1000 USD, with at most six decimals |
| Time limit | from 1 to 86400 whole seconds, which the page shows in minutes, so at most 1440 |

To use a model that the list does not offer, set it as the `Model` of the role in the file of the worker or in its
environment, see [Configuration](configuration.md#settings), and restart the worker. The list of that role then holds it.
A stored row with such a model is no longer used once the file names another model. The page says so under the agent, and
"Save changes" replaces the row with what the page shows.

When you upgrade, update and start the worker before the panel. The worker applies the migrations and records the values
of its file, and the panel does neither.

A role with a stored change no longer follows the file of the worker. To put it back on the file, delete its rows in the
database, which `docker exec -it cade-postgres psql -U cade -d cade` opens. The first statement does that for the writer,
and the second one for every role. A role is stored as `writer`, `reviewer`, `planner`, `sweep` or `triage`. The next run
of the role takes the values of the file again.

```sql
delete from role_settings where role = 'writer';
delete from role_settings;
```

## Upgrade an existing installation

### The order of an update

Update in this order, and run the commands from the repository root. Where a command depends on how the worker runs, the
step gives both, the one for [a unit](#run-the-worker-and-the-panel-as-services) and the one for a worker in a terminal.

1. Stop the worker, and the panel when it runs. A running task goes back into the queue and loses no attempt. In a
   terminal, press Ctrl+C. For units, run these, and leave out the second one when the panel has no unit.

   ```bash
   systemctl --user stop cade-worker
   systemctl --user stop cade-panel
   ```

2. Keep a dump of the database and a copy of the published folders, and note the commit of the checkout, which
   [the way back](#go-back-to-an-older-worker) needs. The names `cade-before-update.dump`, `worker-before-update` and
   `panel-before-update` must be free, so move those of an earlier update away first. The dump would replace an older one,
   and `cp -a` copies into a folder that exists. Leave out the `cp` line of a process that has no published folder, such as
   one that runs in a terminal.

   ```bash
   git rev-parse HEAD
   docker exec cade-postgres pg_dump -U cade -d cade --format=custom > ~/.local/share/cade/cade-before-update.dump
   cp -a ~/.local/share/cade/worker ~/.local/share/cade/worker-before-update
   cp -a ~/.local/share/cade/panel ~/.local/share/cade/panel-before-update
   ```

   Then read the whole dump once, which changes nothing. Go on only when the command prints nothing and ends with 0. A dump
   that was cut short or is empty gives an error here, and `pg_restore --list` would not notice a cut one.

   ```bash
   docker exec -i cade-postgres pg_restore --file=/dev/null < ~/.local/share/cade/cade-before-update.dump
   ```

3. Update the checkout. This comes after the stop, because a running worker reads its prompts from there.

   ```bash
   git pull --ff-only origin main
   ```

4. Recreate the containers that the compose file changed, while no worker runs, and check the proxy.

   ```bash
   docker compose -f deploy/compose.yaml up -d --wait
   ```

   With a [run event broker](#the-run-event-broker), use `docker compose -f deploy/compose.yaml --profile view up -d --wait`
   instead, so that the broker is covered too.

   A changed `deploy/squid.conf` alone does not make compose recreate the proxy, and Squid
   [reads the file at its start](../architecture/egress-proxy.md#adding-a-host). When
   `git diff <commit> HEAD -- deploy/squid.conf`, with the commit of step 2, shows a change and `up` did not recreate
   `cade-proxy`, restart the proxy.

   ```bash
   docker compose -f deploy/compose.yaml restart cade-proxy
   ```

   Then check the proxy.

   ```bash
   scripts/check-egress.sh
   ```

5. Build the sandbox image when the update changed it, before a worker starts. This command shows what changed in the
   inputs of the image since the commit that you noted in step 2.

   ```bash
   git diff <commit> HEAD -- deploy/cade.env harness/image harness/managed scripts/build-sandbox-image.sh
   ```

   The image changed when this shows a change under `harness/image/` or `harness/managed/`, a change of the build script,
   or a changed line of `deploy/cade.env` for `CLAUDE_CODE_VERSION`, `NODE_VERSION`, `NODE_SHA256`, `TMUX_VERSION`,
   `TMUX_SHA256` or `SANDBOX_IMAGE_NAME`. When it changed, build it.

   ```bash
   scripts/build-sandbox-image.sh
   ```

   A task that starts while its image is missing goes to `needs_human` at once, see
   [Troubleshooting](troubleshooting.md#a-command-exits-with-3-before-anything-runs).

6. Publish the worker and start it. It applies the new migrations before its loops start, all in one transaction. For a
   unit, run these.

   ```bash
   dotnet publish src/Cade.Worker -c Release -o ~/.local/share/cade/worker
   systemctl --user start cade-worker
   ```

   In a terminal, set the same variables as before and run this.

   ```bash
   dotnet run --project src/Cade.Worker -- worker
   ```

7. Publish the panel and start it. It comes after the worker, see
   [The settings of the agents](#the-settings-of-the-agents). A panel that is newer than the database answers most of its
   pages with a failure. For a unit, run these.

   ```bash
   dotnet publish src/Cade.Panel -c Release -o ~/.local/share/cade/panel
   systemctl --user start cade-panel
   ```

   In a terminal, set the same variables as for [The panel](#the-panel) and run these.

   ```bash
   (cd src/Cade.Panel/Client && npm ci && npm run build)
   dotnet run --project src/Cade.Panel
   ```

8. Switch a new setting on by adding its line and restarting, one setting at a time.
   [Configuration](configuration.md#settings) lists the settings. `Cade__RepositoryCopy__PollSeconds` switches on the copy
   for [the page Repositories](#the-page-repositories), and `Cade__Spans__RetentionDays` and
   `Cade__Telemetry__OtlpEndpoint` belong to [Telemetry](#telemetry). `Cade__Kafka__BootstrapServers` belongs to
   [the run event broker](#the-run-event-broker). Start the broker first, and give this one line to the worker and to the
   panel. In a unit the line stands under `[Service]`, such as this one in `cade-worker.service`.

   ```ini
   Environment=Cade__RepositoryCopy__PollSeconds=60
   ```

   Then load the unit again and restart it.

   ```bash
   systemctl --user daemon-reload
   systemctl --user restart cade-worker
   ```

   In a terminal, stop the process with Ctrl+C, export the variable and start the process again, as in this example.

   ```bash
   export Cade__RepositoryCopy__PollSeconds=60
   dotnet run --project src/Cade.Worker -- worker
   ```

Five things have no switch, and each acts as soon as the update reaches it.

| What | Acts from |
|---|---|
| The prompts offer an agent that writes code [a document for you](../architecture/harness.md#the-document-for-the-owner) | the first run after the update |
| The panel takes [your commands and your stop of a task](../architecture/panel.md#commands-and-the-stop) | the start of the panel |
| What you save on [the page Settings](#the-settings-of-the-agents) wins over the file of the worker, for night runs too | the start of the panel |
| The panel offers [actions on an issue or a pull request](../architecture/panel.md#the-buttons-of-an-item), a merge included. It still offers them after you switch the copy of GitHub off again | the first copy of GitHub |
| The proxy has a [health check](../architecture/egress-proxy.md#health-check) and [starts without a pid file](../architecture/egress-proxy.md#no-pid-file) | the recreated container of step 4 |

### Changes for older installations

A sandbox image without tmux 3.8a is on an older base. The image now has tmux 3.8a, git 2.45
or later and the pager `less`, so rebuild it and the test images once.

```bash
scripts/build-sandbox-image.sh
scripts/build-test-images.sh
```

An installation made before run networks has a network `cade-sandbox`. The compose file no longer defines it, and
`cade-proxy` leaves it when compose recreates the container. Remove the old network once after the update.

```bash
docker network rm cade-sandbox
```

A proxy container made before the health check can lose its egress after a reboot, see
[Troubleshooting](troubleshooting.md#no-sandbox-has-egress-after-a-restart). Recreate it once while no worker runs. Run
the command in a checkout that stays on the disk, because the container mounts `deploy/squid.conf` from there.

```bash
docker compose -f deploy/compose.yaml up -d --wait cade-proxy
```

When the container was created by hand and not by compose, the command fails with `The container name "/cade-proxy" is
already in use`. Remove it with `docker rm -f cade-proxy` and run the command again. The access log is in the volume
`cade-squid-logs` and stays.

## Task file

A task is one markdown file, and its name without `.md` is the task id. The id is lowercase words joined by `-`. The
first line is the title, which has 3 to 8 words, starts with an uppercase letter, has no period at the end and holds no
control or format characters, such as a tab or a zero-width space. Five sections are read, and `## Goal`,
`## Acceptance criteria` and `## Kind` are required.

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

`## Kind` holds one of `spec`, `feature`, `fix`, `chore` and `epic`. `## Parent` holds one task id and `## Depends on` holds one
`- <task id>` line per dependency. A heading may start with `## ` or `### `, matches in any letter case and ignores
spaces at its end. A section whose only content is `_No response_` counts as empty. An empty `## Parent` and an empty
`## Depends on` mean none, and an empty `## Goal` or `## Acceptance criteria` is refused. A section may appear once. A
task may not depend on itself, list a dependency twice, or depend on its parent. A task file refuses the issue
references `#<number>`, which only the tasks that come from an issue use.
`cade enqueue` checks these sections and stores them in the queue, see [Task queue](../architecture/task-queue.md#enqueue).
A file that breaks a rule makes the command exit with 3 and print the rule, see
[Run records](../architecture/run-records.md#task-file). A `feature` task lists its `spec` task under `## Depends on`,
which is why the example above names `add-health-spec`.

## Add the templates to a project

`harness/templates/` holds an issue form and a pull request template for the repository that CADE works on. Copy both
files byte for byte into `.github/` of that repository.

| From | To |
|---|---|
| `harness/templates/ISSUE_TEMPLATE/cade-task.yml` | `.github/ISSUE_TEMPLATE/cade-task.yml` |
| `harness/templates/pull_request_template.md` | `.github/pull_request_template.md` |

Commit them on the default branch, because GitHub shows a template only from there. The form applies no label. When an
issue is ready, add the label `agent` to it yourself on GitHub, or use "Give it to CADE" on
[the page Repositories](#the-page-repositories) of the panel. After a later change of a template in `harness/templates/`,
copy the file again. To check a copy, compare it with the original.

```bash
diff harness/templates/ISSUE_TEMPLATE/cade-task.yml /path/to/project/.github/ISSUE_TEMPLATE/cade-task.yml
diff harness/templates/pull_request_template.md /path/to/project/.github/pull_request_template.md
```

## Enable intake for a repository

Intake lets the owner start a task by opening an issue. It is off until a repository is configured. The steps below
turn it on for one repository, for example `Zambrzyckii/Claushh`.

1. Give the token in `CADE_GITHUB_TOKEN` the permission Issues set to read and write, next to Contents and Pull
   requests. Editing the permissions of a fine-grained token keeps its value, so the secrets file stays as it is. The
   poller lists issues with the read permission, and the labels and comments that CADE writes need the write permission.
2. Make sure the repository has a line in `harness/projects.json`, see [Harness](../architecture/harness.md#router). A
   repository without one gets a comment on each issue and no task.
3. Create the six labels in the repository. CADE adds and removes the middle four on its own. It puts `agent:proposed` on
   an epic it proposes and removes it once you start the epic with `agent`. The label `agent` starts work. CADE puts it on
   the issues of a split that you approved, see [Intake](../architecture/intake.md#issues-cade-creates). On an issue that
   exists, CADE writes it only when you gave that issue to CADE in the panel.

   ```bash
   gh label create agent --repo Zambrzyckii/Claushh --color 1d76db --description "CADE may start this issue"
   gh label create agent:needs-spec --repo Zambrzyckii/Claushh --color fbca04 --description "Not ready for CADE yet, see its comment"
   gh label create agent:routine --repo Zambrzyckii/Claushh --color 0e8a16 --description "CADE pull request, no gate rule fired"
   gh label create agent:needs-decision --repo Zambrzyckii/Claushh --color d93f0b --description "CADE pull request or change that needs the owner's decision"
   gh label create agent:awaiting-owner --repo Zambrzyckii/Claushh --color 5319e7 --description "Waits for the owner"
   gh label create agent:proposed --repo Zambrzyckii/Claushh --color c5def5 --description "Proposed by CADE, add agent to start it or close it"
   ```

4. Name the repository in the environment of the worker, then start the worker as in the next section. The base branch is
   `main` unless `Cade__Intake__Repositories__0__BaseBranch` says otherwise. Another repository takes the next index.

   ```bash
   export Cade__Intake__Repositories__0__Repository=Zambrzyckii/Claushh
   ```

5. Open an issue from the form that [Add the templates to a project](#add-the-templates-to-a-project) copied. When it is
   ready, add the label `agent`, or give it to CADE in the panel.

Within a minute the worker reads the issue. A ready issue becomes the task `<project>-issue-<number>`. An issue that is
not ready gets a comment that lists the problems and the label `agent:needs-spec`, and CADE reads it again after every
edit. The poller ignores issues and pull requests of other authors, whatever labels they carry. How it decides is in
[Intake](../architecture/intake.md).

### The night

A repository that intake reads can also have a night. Between 01:00 and 05:00 CADE reads the repository once, judges
what it found and files the findings worth an issue with the label `agent:proposed`. In the morning start an issue that
you want, with "Make it a task" in the panel or by adding `agent` on GitHub. Refuse another one with "Reject the
finding" in the panel or by closing it. **The night starts paid runs without asking**, up to the caps in
[Configuration](configuration.md#the-night-window).

A repository has a night when all of these hold.

| What | Where |
|---|---|
| The repository is listed under `Cade:Intake:Repositories` | step 4 above |
| The project has a sweep skill, which says what to look at | `harness/projects/<project>/sweep-skill.md` |
| The self-start gate is open | `selfStart` in `harness/projects/<project>/policy.json`, see [Trust ladder](../architecture/trust-ladder.md#self-start-gate) |

The label `agent:proposed` of step 3 belongs to the filing and is no condition for the night. The night does not check that it
exists and starts its paid runs without it, so create it first.

To switch the night off for one project, remove its `sweep-skill.md`. Intake goes on without it. The next night then leaves
a row in the table `jobs` with the outcome `no_sweep_skill` and starts nothing. The rows say how each night ended.

```sql
select repo, night, outcome, progress, reason, runs_started, cost_usd, findings_waiting from jobs order by night desc, repo;
```

## Answer, retry and ask for a fix

The owner steers a task with comments. CADE reads them in the same minute pass as the issues. It acts only on comments
that your own account wrote, and it ignores comments by other users and its own comments. The one exception is a review
bot that you list, see below.

| When | Where | Write | What CADE does |
|---|---|---|---|
| The task waits for an answer, in `awaiting_answer` | the issue | the answer as plain text | Starts a new attempt with the question and your answer added to the task |
| The task stopped and needs you, in `needs_human` | the issue | `/retry` and an optional hint | Starts a new attempt with three more tries and the hint added to the task |
| The pull request of the task is open | the pull request | `/fix` and what to change | Starts a fix round on the pull request, with your request added to the task |

CADE answers a command with a short comment. A comment that CADE cannot use gets one reply that starts with `CADE ignored
this comment,` and says why, for example that `/fix` works on the pull request and `/retry` works on the issue. Plain text
in any other state gets no reply, so you can still talk on the issue.

A few rules to know.

- A comment counts only from the second in which the task entered its waiting state. An older comment, even one you edit
  later, is never an answer or a command.
- One comment acts once. When you write several commands before CADE reads them, only the oldest one that CADE can apply acts.
- `/fix` needs a description. A comment over 8 KiB is refused with a reply when it starts with `/` or when CADE waits
  for your answer. A long log that you paste as plain talk on a failed task or on a pull request gets no reply.
- CADE reads your conversation comments only. Your comments on a line of the diff and the text of your review are never
  read, so write `/fix` in the conversation tab of the pull request.
- CADE compares the time of your comment with the time that its own server set for the waiting state, so the server must
  keep NTP time. When the server clock is ahead of GitHub's, an answer written within that lead is treated as older and
  ignored. Write it again.

When you close a pull request without merging it, the task stays `delivered` with the pull request closed. No command
starts it again and CADE no longer reads its comments. Close the issue to end the task, and open a new issue with the
spec written again to try once more.

CADE can answer a review bot for you. Put the numeric GitHub id of its account into `externalReviewers` of
`harness/projects/<project>/policy.json`. CADE then waits 15 minutes after a delivery, reads what that account wrote on the
pull request and starts one fix round with it. It does so once for each pull request, and it says so in a comment when the
round starts and when the round changes nothing. A later comment of the bot is yours to answer with `/fix`. Never list your
own account. See [Task pipeline](../architecture/task-pipeline.md#the-external-review-round).

A `/fix` that you write before the round starts goes first, and the bot then gets its turn after the next delivery. When the
round asks you a question or stops, an answer or a plain `/retry` lets it go on, and a `/retry` with text replaces the bot's
request with yours.

## Run the worker

The worker is one process that runs the queue slots, the reaper, the outbox dispatcher and the merge observer until it is stopped, and the issue poller and the night loop when a repository is configured, see
[Worker](../architecture/worker.md). It needs the pieces from the sections above. That means a passing
`scripts/preflight.sh`, the image `cade/sandbox:2.1.356` (`scripts/build-sandbox-image.sh`), the running proxy and
database, the secrets file and the database password file. Start it from the repository root, because `Cade:Harness:Path`
is `harness` and is resolved against the current directory.

```bash
dotnet run --project src/Cade.Worker -- worker
```

The worker applies the database migrations first, so a fresh database needs no extra step. It then removes the
sandboxes and run networks and archives the workspaces that a worker that died left behind, and logs one line with the
four counts, for example `Startup sweep removed 0 sandboxes and 0 run networks, archived 0 workspaces and removed 0 git directories`. After that it claims
tasks, two at a time. Every log line goes to stderr. The scope of a line shows `Task <task id> attempt <n>` for the claim, and during a run also
`Run <run id> task <task id>`. The worker prints nothing on stdout. A second worker on the same host would lose its sandboxes to that sweep,
so start one worker only.

## Enqueue a task

`cade enqueue` puts one task file into the queue. It does not need a running worker, only the database. Run it from the
repository root, because it reads the harness files of the repository.

```bash
dotnet run --project src/Cade.Worker -- enqueue --repo Zambrzyckii/Claushh --task tasks/add-health-endpoint.md --base main
```

`--repo`, `--task` and `--base` are required. `--priority <n>` is optional, defaults to 0 and takes any integer. A task
with a higher priority is claimed first. Any other form, including a missing, repeated or unknown option, prints the usage
line on stderr and exits with 2.

```
usage: cade worker | cade enqueue --repo <owner/name> --task <file> --base <branch> [--priority <n>] | cade retry <task>
```

The command checks the task file, the repository name and the base branch. It refuses a task id of
the form `<project>-issue-<number>`, which is reserved for tasks that come from issues, with `Task id '<id>' is reserved
for issue tasks.` Then it runs the harness preflight, `HarnessPreflight.Check`, which reads the harness files of the
repository before the database is migrated. The issue poller runs the same preflight before it takes new issues, see
[Intake](../architecture/intake.md#harness-preflight). The project is the one that `harness/projects.json` gives for the
repository, so
`Zambrzyckii/Claushh` is `claushh`. The project instructions come from `harness/projects/claushh/CLAUDE.md`. The checks
come from `harness/projects/claushh/verifiers.json` and the optional services from
`harness/projects/claushh/sidecars.json` in the same folder, and the policy from `harness/projects/claushh/policy.json`. The prompt templates are `harness/prompts/task.md`, `fix.md`, `continue.md`, `review.md`, `plan.md`, `sweep.md` and `triage.md`. The review rules are in `review-skill.md` of the project folder and the rules for splitting an epic in `plan-skill.md`. The optional `sweep-skill.md` says what a sweep looks at, and a file that is there must hold text. A task
that fails one of these checks is never inserted. The
command then inserts the task with the source `file` and the task id as its external id, and prints one line on stdout.

| Output | Meaning |
|---|---|
| `task add-health-endpoint (1): queued` | The task is in the queue. The number is the row id |
| `task add-health-endpoint (1): already exists, queued` | A task with this id was enqueued before and nothing changed. The word after the comma is its state now |

A task is identified by its file name, so enqueuing the same name again never replaces the first task, even when the file
changed, and a delivered task never runs again. A new attempt at changed work needs a new file name. The queue also
refuses a task that depends on an unknown task and a `feature` task that depends on no `spec` task, and the command then
exits with 3 and inserts nothing.

A new target project needs a line in `harness/projects.json` that maps its repository to a project name, and a folder
`harness/projects/<project>/` with `CLAUDE.md`, `verifiers.json`, `review-skill.md`, `plan-skill.md` and `policy.json`. A `sweep-skill.md` is optional. A repository that
has no line fails the command with `Repository '<owner/name>' has no project in harness/projects.json.` and exit code 3.
The formats are in [Harness](../architecture/harness.md#router).

## Read a task's state

The state of every task is in the `tasks` table. The command below uses the container's local socket, so it needs no
password.

```bash
docker exec cade-postgres psql -U cade -d cade -c "select slug, status, attempt, status_reason, pull_request_url, merge_state from tasks"
```

`status` is one of the states in [Task states](../architecture/task-states.md). A task that waits for you is in
`needs_human`, and `status_reason` says why. A delivered task has its `pull_request_url`, and `merge_state` follows the
pull request until it is merged or closed.

## Retry a task

`cade retry <task>` moves a task from `needs_human` back to `queued` and grants it three more attempts. It does not
need a running worker, and a worker that runs claims it at its next poll. The exception is a task that depends on a
task that was closed without a merge, with or without a pull request. The merge observer moves it back to `needs_human` within
`MergePollSeconds`, with the reason `dependency <task id> was closed without merge`, so it is never claimed.

```bash
dotnet run --project src/Cade.Worker -- retry add-health-endpoint
```

| Output | Exit code | Meaning |
|---|---|---|
| `task add-health-endpoint: queued again` on stdout | 0 | The task was in `needs_human` and is queued |
| `no task add-health-endpoint` on stderr | 1 | No task has this id |
| `task add-health-endpoint is queued, only needs_human can be retried` on stderr | 1 | The task is in another state, which is named in the message, and it is left alone |

Read `status_reason` before you retry, because the cause is still there when it is a broken task or a failed push. A
retry runs the task again from the start, and the failed outbox rows stay as history.

## Stop the worker

Stop the worker with Ctrl+C or SIGTERM. The worker cancels every running attempt, removes its sandboxes, hands every
task back as `queued` with the reason `attempt cancelled`, spends no attempt of the task and exits with 0. The hosted services get up to 60 seconds for
that. A worker that a script starts in the background with `cmd &` ignores SIGINT and SIGQUIT, because a non-interactive
shell starts such a command with both signals ignored, so stop it with SIGTERM (`kill <pid>`). After SIGKILL or a power
loss the sandbox keeps running and the task keeps its lease until it expires. The reaper of the next worker returns the
task to the queue, and the startup sweep of that worker removes the orphan sandbox and archives the leftover workspace,
see [Troubleshooting](troubleshooting.md#what-the-startup-sweep-cleans-up-after-a-crash).

## Run the worker and the panel as services

With systemd the worker and the panel can run as services, which start again when they end. The units below run
published copies of both. Publish them from the checkout, which the units expect at `~/CADE`.

```bash
dotnet publish src/Cade.Worker -c Release -o ~/.local/share/cade/worker
dotnet publish src/Cade.Panel -c Release -o ~/.local/share/cade/panel
```

The units are user units in `~/.config/systemd/user/`. They keep running after a logout and a reboot when lingering is on
for your user. Save this one as `cade-worker.service`.

```ini
[Unit]
Description=CADE worker
StartLimitIntervalSec=0

[Service]
Type=simple
WorkingDirectory=%h/CADE
Environment=DOTNET_CLI_TELEMETRY_OPTOUT=1
ExecStart=/usr/bin/dotnet %h/.local/share/cade/worker/Cade.Worker.dll worker
KillSignal=SIGTERM
TimeoutStopSec=90
Restart=always
RestartSec=15

[Install]
WantedBy=default.target
```

Save this one as `cade-panel.service`.

```ini
[Unit]
Description=CADE panel
StartLimitIntervalSec=0

[Service]
Type=simple
WorkingDirectory=%h/.local/share/cade/panel
Environment=DOTNET_CLI_TELEMETRY_OPTOUT=1
ExecStart=/usr/bin/dotnet %h/.local/share/cade/panel/Cade.Panel.dll
KillSignal=SIGTERM
Restart=always
RestartSec=15
MemoryMax=512M

[Install]
WantedBy=default.target
```

- The worker has the checkout as its working directory, because it reads `harness/` from there.
- The panel finds its settings file and its client in its own folder.
- A setting is one `Environment=` line under `[Service]`, with the `Cade__` name that
  [Configuration](configuration.md#settings) gives.
- No secret ever stands in a unit. The worker reads the secrets file and the database password file itself, and the panel
  reads the database password file.
- The worker gets 90 seconds to stop, because its loops, its last exports and its last run events take up to 72 seconds
  together. The numbers are in [What a stop waits for](../architecture/worker.md#what-a-stop-waits-for).
- `MemoryMax` is a ceiling for the panel. The kernel stops a panel that reaches it, and the restart rule starts it again.

Stop a worker that runs in a terminal first, because a host runs one worker only. Then load the units, turn lingering on
and start both now and at every boot.

```bash
systemctl --user daemon-reload
loginctl enable-linger
systemctl --user enable --now cade-worker cade-panel
```

Stop a unit, start it again and read its log with these. They take `cade-panel` in the same way.

```bash
systemctl --user stop cade-worker
systemctl --user start cade-worker
journalctl --user -u cade-worker
```

### Open the panel of another machine

The panel listens on the loopback address of its own machine only. To open it from another PC, forward a port over SSH
from that PC and leave the command running.

```bash
ssh -N -L 28080:127.0.0.1:18080 <user>@<machine>
```

Then open `http://localhost:28080` in a browser on that PC. The panel answers a loopback name with any port, so the
forwarded port works. The panel has no sign-in, so whoever can open the port can use it.

## Go back to an older worker

An older worker does not know the types of actions that came after it. A worker from before the commands of the panel
does not know `post_command`. A worker from before the actions on issues and pull requests does not know the six types of
an item, which are `merge_pull_request`, `close_pull_request`, `close_issue_silently`, `post_owner_comment`,
`change_labels` and `start_issue`. The outbox of such a worker stops at the first pending action of a type that it does
not know, and no action behind it runs.

The database stays. An older worker ignores the migrations that it does not know. Go back in this order, from the
repository root.

1. Stop the worker and the panel. In a terminal, press Ctrl+C. For units, run these, and leave out the second one when the
   panel has no unit. `disable` also keeps the newer panel from starting at the next boot, so that it writes no action
   that the older worker does not know.

   ```bash
   systemctl --user stop cade-worker
   systemctl --user disable --now cade-panel
   ```

2. Fail the pending actions.

   ```bash
   docker exec cade-postgres psql -U cade -d cade -c "update outbox_actions set status = 'failed', last_error = 'CADE went back to an older worker, which cannot carry out this action.', updated_at = now() where status = 'pending' and (item_repo is not null or type = 'post_command')"
   ```

   The statement fails every pending action of an item and every pending command of the panel, and it changes no other
   action. A worker that knows the commands of the panel loses the pending ones too. An action that the worker already
   tried may have reached GitHub, so check its issue or pull request.

   When a migration harmed data, also put back the dump of [the update](#the-order-of-an-update). Every task since the
   dump is lost with it. Check the dump again right before that.

   ```bash
   docker exec -i cade-postgres pg_restore --file=/dev/null < ~/.local/share/cade/cade-before-update.dump
   ```

   Never drop the database when this command prints an error. When it prints nothing and ends with 0, put the dump back
   with these commands.

   ```bash
   cd ~/.local/share/cade
   docker exec cade-postgres psql -U cade -d postgres -c "drop database cade" -c "create database cade owner cade"
   docker exec -i cade-postgres pg_restore -U cade -d cade --no-owner --exit-on-error < cade-before-update.dump
   cd -
   ```

3. For units, put the copies of the published folders back. Leave out the two lines of the panel when it had no published
   folder before the update. The names `worker-failed` and `panel-failed` must be free.

   ```bash
   mv ~/.local/share/cade/worker ~/.local/share/cade/worker-failed
   cp -a ~/.local/share/cade/worker-before-update ~/.local/share/cade/worker
   mv ~/.local/share/cade/panel ~/.local/share/cade/panel-failed
   cp -a ~/.local/share/cade/panel-before-update ~/.local/share/cade/panel
   ```

4. Check out the commit that you noted before the update, which the older version was built from.

   ```bash
   git diff <commit> HEAD -- deploy/squid.conf
   git switch --detach <commit>
   ```

   The proxy mounts `deploy/squid.conf` from the checkout, so bring the proxy to this commit too, before the worker starts.

   ```bash
   docker compose -f deploy/compose.yaml up -d --wait cade-proxy
   ```

   When the `git diff` above showed a change and `up` did not recreate `cade-proxy`, restart the proxy.

   ```bash
   docker compose -f deploy/compose.yaml restart cade-proxy
   ```

   Then check the proxy.

   ```bash
   scripts/check-egress.sh
   ```

5. Start the worker. For a unit, run this.

   ```bash
   systemctl --user start cade-worker
   ```

   In a terminal, set the same variables as before and run this.

   ```bash
   dotnet run --project src/Cade.Worker -- worker
   ```

   Start the panel again only when you put its older folder back, or when it runs in a terminal and the older version has
   one. A unit starts with `systemctl --user enable --now cade-panel`, and a terminal as in [The panel](#the-panel).

A worker from before the commands of the panel also skips a command that the panel has posted as a comment and that no
worker has read yet, because that comment carries the mark of CADE. Write such a command again by hand, as a comment on
the issue, or on the pull request for `/fix`. [Answer, retry and ask for a fix](#answer-retry-and-ask-for-a-fix) says
what to write. Write a command that the statement failed by hand too.

## Exit codes

| Exit code | Meaning |
|---|---|
| 0 | `worker` was stopped with Ctrl+C or SIGTERM, `enqueue` queued the task or found it, or `retry` queued it again |
| 1 | `retry` found no such task, or the task is not in `needs_human` |
| 2 | The command line is not one of the three commands, or an option is missing, repeated or unknown |
| 3 | An input check failed, a configuration key is retired, malformed or invalid, `appsettings.json` is unreadable, or the worker could not start. The message is on stderr, one line for each problem and no stack trace for an error the operator can fix |

The errors that the operator can fix print one line. They are the task file, the repository name, the base branch, the
harness files, the database password file that is missing, unreadable or invalid, a bad configuration value, and a startup
sweep that failed with a `CadeException`. A secrets file that is missing or invalid, a missing git identity and a sandbox
image that is not built are not command errors. They fail the preparation of an attempt, and the task shows the message in
its `status_reason`, after it is queued again or, for the sandbox image, in `needs_human`, see
[Troubleshooting](troubleshooting.md#a-command-exits-with-3-before-anything-runs).
Any other exception, such as a Docker daemon that is down, also exits with 3, prints its message and logs its stack trace.

## Inspect a run

Every attempt that reaches the sandbox leaves a run directory `<DataRoot>/runs/<runId>/`, by default
`~/.local/share/cade/runs/<runId>/`. It holds `record.json`, `transcript.jsonl` and `stderr.log`, described in
[Run records](../architecture/run-records.md). The folder `handoff/`, when the run had one, holds what the agent wrote
at `/handoff`, neither checked nor redacted, so read it with a plain viewer. The folder `document/` holds the checked
and redacted copy of [a document of the agent](../architecture/run-records.md#the-document-of-an-agent) when one was
kept. The record of an agent run is missing only when
`IRunRecordStore.SaveAsync` itself fails. The task then goes to `needs_human` with the reason
`could not save the run record: <message>`. A verifier run has a folder of its own,
`<taskId>-<yyyyMMddHHmmss>-verify-<n>`, with the check output in `transcript.jsonl` and `stderr.log` and never a
`record.json`. A run that ends in
`AgentFailed`, `TimedOut`, `SecretDetected` or `Cancelled` archives its workspace to `<DataRoot>/kept/<runId>.tar`, so you
can look at what the agent left. An `OrchestratorError` archives it only when the workspace already existed, so a failed
mirror fetch or clone leaves none. A run that ended in `Committed` or `NoChanges` deletes its workspace, and when that
delete fails the outcome stays and the leftover workspace is archived like the others. The git directory
`<DataRoot>/gitdirs/<runId>.git` of every run is deleted when the run ends, except a `Committed` run, whose git directory
stays for the push action until the task is delivered. If the archive itself fails, the folder stays in
`<DataRoot>/workspaces/<runId>/` and `error` of `record.json` says `could not archive the workspace: <message>`.

List an archive with `tar -tf <DataRoot>/kept/<runId>.tar` and read single files with `tar -xOf <archive> <path>`. Never
run git in an extracted archive, and never open the extracted folder in an IDE or a shell prompt that runs git, at the
root or in any folder. The agent wrote the files there, and it can leave a `.git` or a bare repository layout (`HEAD`,
`objects/`, `refs/` and `config`) that host git discovers and reads. A `core.fsmonitor`, `core.pager` or hook in its
config would run on your machine, where the secrets file is readable. Inspect the files with a plain viewer and delete
the extracted folder when you are done. The worker itself never opens that `.git`, because it commits, scans and
pushes through its own git directory.

To check a transcript for a token before you publish it, run `scripts/scan-transcript.sh <file>`. It looks for the
values of the secrets file and for three token patterns. The first is the bare prefix `sk-ant-`, which the worker's
commit and comment scans flag too, see [Secret scan](../architecture/run-records.md#secret-scan). The other two are the
GitHub token shapes of the [redaction](../architecture/run-records.md#redaction), `ghp_`, `gho_`, `ghu_`, `ghs_` or
`ghr_` followed by at least 30 letters or digits, and `github_pat_` followed by at least 22 letters, digits or `_`. It
reads the secrets file with the rules of the worker and honours `Cade__Storage__SecretsFile`. It does not check the
file mode, so it also reads a file with a group or other permission bit, which the worker rejects. Two more inputs are
read differently, a lone carriage return inside a line and whitespace outside ASCII, see
[Configuration](configuration.md#secrets-file). It prints `secret found: <KEY>`, `secret found: sk-ant- pattern`,
`secret found: ghp_ and friends pattern` or `secret found: github_pat_ pattern` and exits with 1, and it prints
`clean <file>` and exits with 0 otherwise. Each of these cases exits with 2 and prints its message on stderr, where
every message starts with `scan-transcript.sh:`.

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
seconds for a container labelled `cade.role=agent` and reads `memory.peak` and the `oom_kill` count of its
cgroup every second until the container is gone. When more than one sandbox container is running and no name is given,
the script exits 1 and names them. The container name selects one of them. A wrong number of arguments prints the usage line and
exits 2. The script writes one line,
`peak_bytes=<n> peak_mib=<n> oom_kill=<n> container=<name>`, to the output file. A non-zero `oom_kill` is the signal
that the memory limit was hit. With `Init = true` the kernel usually kills the largest process of the container and
not the whole container, so the exit code 137 is not a reliable signal. The script reads the cgroup v2 files under
`/sys/fs/cgroup/system.slice/docker-<container id>.scope/`, which is the layout of the systemd cgroup driver.
The script assumes that driver, so with another one it exits 1 with
`sample-memory.sh: the cgroup of container <name> was not found under /sys/fs/cgroup/system.slice, which assumes the systemd cgroup driver`.

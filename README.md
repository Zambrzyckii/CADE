# CADE

CADE (Controlled Agent Development Engine) is a self-hosted harness that runs Claude Code in Docker sandboxes and
turns tasks into pull requests. It gives the agent a fresh copy of the target repository behind an egress proxy,
then pushes the result as an `agent/<task>` branch with a pull request that a person reviews and merges.

## Status

Stage 0, the walking skeleton, is done. A one-shot command ran the five stage 0 tasks against Claushh, eight runs in
all, and opened two pull requests. The command is gone. CADE is now a worker that takes tasks from a Postgres queue.

## Quick start

Everything runs on Linux from the repository root. [Setup](docs/operations/setup.md) has the details and the
expected output of the checks, the proxy and the commands, and [Sandbox image](docs/architecture/sandbox-image.md) has
those of the image build.

1. Install Docker with the compose plugin, the .NET 10 SDK, a global git identity and a logged-in GitHub CLI.
2. Create `~/.config/cade/secrets.env` with mode 600, holding `CLAUDE_CODE_OAUTH_TOKEN` and `CADE_GITHUB_TOKEN`, as
   [Setup](docs/operations/setup.md#secrets) describes.
3. Create the database password file `~/.config/cade/postgres.env` with mode 600, as the section
   [Database](docs/operations/setup.md#database) of Setup describes. Compose fails without it.
4. Check the PC.

   ```bash
   scripts/preflight.sh
   ```

5. Build and verify the sandbox image.

   ```bash
   scripts/build-sandbox-image.sh
   scripts/verify-sandbox-image.sh
   ```

6. Start the proxy and the database and check the egress rules.

   ```bash
   docker compose -f deploy/compose.yaml up -d --wait
   scripts/check-egress.sh
   ```

7. Start the worker. It applies the database migrations, cleans up after a worker that died and then waits for tasks. It
   needs a line in `harness/projects.json` that maps the target repository to `<name>`, and the files
   `harness/projects/<name>/CLAUDE.md` with the rules for the repository, `harness/projects/<name>/verifiers.json` with
   its checks, `harness/projects/<name>/review-skill.md` with the review rules, `harness/projects/<name>/plan-skill.md`
   with the rules for splitting an epic and `harness/projects/<name>/policy.json` with its policy, as [Harness](docs/architecture/harness.md#router) describes.
   `harness/projects/claushh/` is the one for Claushh. Leave it running and use a second terminal for the next step.

   ```bash
   dotnet run --project src/Cade.Worker -- worker
   ```

8. Enqueue a task. The worker takes it, runs it in a sandbox and delivers a pull request. Stop the worker with Ctrl+C.

   ```bash
   dotnet run --project src/Cade.Worker -- enqueue --repo <owner>/<name> --task <task file> --base main
   ```

   It prints `task <id> (<row id>): queued`. [Setup](docs/operations/setup.md#read-a-tasks-state) shows how to read the
   state of the task, and [Setup](docs/operations/setup.md#retry-a-task) how to retry one that waits for you.

Issues are the second way in. When `Cade__Intake__Repositories__0__Repository` names a repository, the worker reads the
open issues that you opened and labelled `agent` there, queues the ready ones as tasks and comments on the others.
[Setup](docs/operations/setup.md#enable-intake-for-a-repository) has the steps and [Intake](docs/architecture/intake.md)
the rules.

## Documentation

[docs/README.md](docs/README.md) is the index of the architecture pages and the operations guides.

## License

The project's code is under the [MIT License](LICENSE).

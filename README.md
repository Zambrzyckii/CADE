# APSS

APSS (automatic problem solving system) is a self-hosted harness that runs Claude Code in Docker sandboxes and
turns tasks into pull requests. It gives the agent a fresh copy of the target repository behind an egress proxy,
then pushes the result as an `agent/<task>` branch with a pull request that a person reviews and merges.

## Status

Stage 0, the walking skeleton, is done. The `run-once` command ran the five stage 0 tasks against Claushh, eight
runs in all, and opened two pull requests. What was checked, and what stage 1 should change, is in
[Stage 0 findings](docs/findings/stage-0.md).

## Quick start

Everything runs on Linux from the repository root. [Setup](docs/operations/setup.md) has the details and the
expected output of the checks, the proxy and the run, and [Sandbox image](docs/architecture/sandbox-image.md) has
those of the image build.

1. Install Docker with the compose plugin, the .NET 10 SDK, a global git identity and a logged-in GitHub CLI.
2. Create `~/.config/apss/secrets.env` with mode 600, holding `CLAUDE_CODE_OAUTH_TOKEN` and `APSS_GITHUB_TOKEN`, as
   [Setup](docs/operations/setup.md#secrets) describes.
3. Check the PC.

   ```bash
   scripts/preflight.sh
   ```

4. Build and verify the sandbox image.

   ```bash
   scripts/build-sandbox-image.sh
   scripts/verify-sandbox-image.sh
   ```

5. Start the proxy and check the egress rules.

   ```bash
   docker compose -f deploy/compose.yaml up -d
   scripts/check-egress.sh
   ```

6. Run one task. APSS needs the file `harness/projects/<name>/CLAUDE.md` with the rules for the target repository,
   where `<name>` is that repository's name in lower case, as [Harness](docs/architecture/harness.md) describes.
   `harness/projects/claushh/` is the one for Claushh.

   ```bash
   dotnet run --project src/Apss.Worker -- run-once --repo <owner>/<name> --task <task file> --base main
   ```

   It prints the outcome, the pull request URL when one was opened, and the path of the run record.

## Documentation

[docs/README.md](docs/README.md) is the index of the design, the decisions, the architecture pages and the
operations guides.

## License

The project's code is under the [MIT License](LICENSE).

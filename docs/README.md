# APSS documentation

APSS (automatic problem solving system) is a self-hosted harness that runs Claude Code in Docker sandboxes and
turns tasks into pull requests. The design is frozen in `design/`, and its key decisions and the stage 0
decisions are recorded as ADRs in `decisions/`.

## Architecture

- [Overview](architecture/overview.md)
- [Sandbox image](architecture/sandbox-image.md)
- [Managed settings](architecture/managed-settings.md)
- [Harness](architecture/harness.md)
- [Egress proxy](architecture/egress-proxy.md)
- [Sandbox runtime](architecture/sandbox-runtime.md)
- [Agent run](architecture/agent-run.md)
- [Git delivery](architecture/git-delivery.md)
- [Run records](architecture/run-records.md)
- [Testing](architecture/testing.md)

## Operations

- [Setup](operations/setup.md)
- [Configuration](operations/configuration.md)
- [Troubleshooting](operations/troubleshooting.md)

## Decisions

- [0001. Own .NET orchestrator with GitHub as the human interface](decisions/0001-own-orchestrator-with-github-as-interface.md)
- [0002. Pluggable sandbox runtime, Docker first](decisions/0002-pluggable-sandbox-runtime.md)
- [0003. Polling GitHub instead of webhooks](decisions/0003-polling-instead-of-webhooks.md)
- [0004. Postgres queue with leases, inbox and outbox](decisions/0004-postgres-queue-with-leases.md)
- [0005. Unmodified `claude -p` with a subscription token](decisions/0005-unmodified-claude-cli-in-print-mode.md)
- [0006. Container as the isolation boundary, egress through an allowlisting proxy](decisions/0006-container-boundary-and-egress-proxy.md)
- [0007. Rules and hooks as managed settings baked into the image](decisions/0007-managed-settings-in-the-image.md)
- [0008. Only the orchestrator pushes, only `agent/` refs](decisions/0008-orchestrator-pushes.md)
- [0009. Owner identity on commits and PRs, fine-grained token without workflows](decisions/0009-owner-identity-and-fine-grained-token.md)
- [0010. The policy gate labels PRs instead of holding them](decisions/0010-policy-gate-labels-prs.md)
- [0011. Postgres sidecar per task for project tests](decisions/0011-postgres-sidecar-for-tests.md)
- [0012. Review by a fresh session, at most two fix rounds](decisions/0012-fresh-reviewer-and-two-fix-rounds.md)
- [0013. One repository, harness in `harness/` versioned by tree hash](decisions/0013-one-repository-with-harness-folder.md)
- [0014. The orchestrator makes the only commit of a run](decisions/0014-orchestrator-makes-the-only-commit.md)
- [0015. Sandbox user's uid and gid come from build arguments](decisions/0015-sandbox-uid-from-build-arguments.md)
- [0016. Project instructions inlined into the prompt](decisions/0016-project-instructions-inlined-in-prompt.md)
- [0017. Data under XDG paths, secrets file with mode 600](decisions/0017-xdg-paths-and-private-secrets-file.md)
- [0018. Documentation tree by component, design frozen](decisions/0018-documentation-by-component.md)
- [0019. The agent-written `.git` is untrusted](decisions/0019-workspace-git-metadata-is-untrusted.md)
- [0020. Kafka as the run event stream from stage 2](decisions/0020-kafka-as-run-event-stream.md)

## Findings

- [Stage 0 findings](findings/stage-0.md)

## Design

- [Design, 2026-12-09](design/2026-12-09-design.md)
- [Stage 0 decisions, 2026-12-10](design/2026-12-10-stage-0-decisions.md)

## Plans

- [Walking skeleton plan, 2026-12-10](plans/2026-12-10-walking-skeleton.md)

## Glossary

- [Glossary](glossary.md)

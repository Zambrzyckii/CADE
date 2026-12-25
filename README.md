<p align="center">
<a href="https://cade.team"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/readme/logo-dark.svg"><img src="docs/assets/readme/logo.svg" alt="CADE" height="60"></picture></a>
</p>

<p align="center">
<a href="https://cade.team"><picture><source media="(max-width: 600px) and (prefers-color-scheme: dark)" srcset="docs/assets/readme/hero-phone-dark.svg"><source media="(max-width: 600px)" srcset="docs/assets/readme/hero-phone.svg"><source media="(prefers-color-scheme: dark)" srcset="docs/assets/readme/hero-dark.svg"><img src="docs/assets/readme/hero.svg" alt="CADE, a software factory for your open issues, the night shift, the small fixes and your backlog" width="100%"></picture></a>
</p>

<p align="center">
<a href="https://cade.team"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/readme/button-site-dark.svg"><img src="docs/assets/readme/button-site.svg" alt="Visit cade.team" height="52"></picture></a>
<a href="#from-an-issue-to-a-pull-request"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/readme/button-how-dark.svg"><img src="docs/assets/readme/button-how.svg" alt="How it works" height="52"></picture></a>
<a href="docs/operations/setup.md"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/readme/button-setup-dark.svg"><img src="docs/assets/readme/button-setup.svg" alt="Setup guide" height="52"></picture></a>
<a href="docs/README.md"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/readme/button-docs-dark.svg"><img src="docs/assets/readme/button-docs.svg" alt="Documentation" height="52"></picture></a>
</p>

<p align="center">
<b>CADE is a software factory that runs in your own cloud.</b><br>
You label a GitHub issue. An agent writes the change, your checks run, a second agent reads the diff,
and a pull request arrives.
</p>

<br>

<h2 align="center">From an issue to a pull request</h2>

<p align="center">
<picture><source media="(max-width: 600px) and (prefers-color-scheme: dark)" srcset="docs/assets/readme/how-it-works-phone-dark.svg"><source media="(max-width: 600px)" srcset="docs/assets/readme/how-it-works-phone.svg"><source media="(prefers-color-scheme: dark)" srcset="docs/assets/readme/how-it-works-dark.svg"><img src="docs/assets/readme/how-it-works.svg" alt="An issue gets the label agent, a writer changes the code in a sandbox, checks and a reviewer read the commit, and the pull request is merged" width="100%"></picture>
</p>

1. **Label an issue.** Put the label `agent` on it. CADE reads your repositories every minute and queues what is ready.
2. **An agent writes the change.** It works on a branch of its own in a Docker sandbox, where it reads, edits and tests.
3. **Checks, then a second agent.** The commit goes through the checks of your project. Then a reviewer reads the diff.
   When one of them says no, a fix run starts, twice at most.
4. **A pull request arrives.** Write `/fix` on it with what to change, and an agent goes back to work.

<br>

<h2 align="center">An agent for every job</h2>

<p align="center">
<picture><source media="(max-width: 600px) and (prefers-color-scheme: dark)" srcset="docs/assets/readme/agents-phone-dark.svg"><source media="(max-width: 600px)" srcset="docs/assets/readme/agents-phone.svg"><source media="(prefers-color-scheme: dark)" srcset="docs/assets/readme/agents-dark.svg"><img src="docs/assets/readme/agents.svg" alt="Planner, writer, reviewer, night sweep and triage pass work to each other between your issues and your pull requests" width="100%"></picture>
</p>

No agent does everything. Each one gets a narrow job and its own limits, and hands its result to the next.

| Role | Its job | Runs on |
|---|---|---|
| **Planner** | Splits an epic into issues that you approve | Opus 5.6 |
| **Writer** | Changes the code and runs the tests | Sonnet 5.6 |
| **Reviewer** | Reads the diff with the review rules of your project | Sonnet 5.6 |
| **Night sweep** | Looks for problems while nobody waits | Sonnet 5.6 |
| **Triage** | Judges every finding and proposes the real ones as issues | Sonnet 5.6 |

The model of each role is one line of [configuration](docs/operations/configuration.md).

<br>

<h2 align="center">Many runs, one conversation</h2>

<p align="center">
<picture><source media="(max-width: 600px) and (prefers-color-scheme: dark)" srcset="docs/assets/readme/network-phone-dark.svg"><source media="(max-width: 600px)" srcset="docs/assets/readme/network-phone.svg"><source media="(prefers-color-scheme: dark)" srcset="docs/assets/readme/network-dark.svg"><img src="docs/assets/readme/network.svg" alt="A turning sphere of agent runs and checks, with you in the middle" width="100%"></picture>
</p>

<p align="center">
Every dot is one piece of work, a run of an agent or a round of checks. The threads are what they hand to each other,
and all of it starts with you.
</p>

<br>

<h2 align="center">It looks for problems while you sleep</h2>

<p align="center">
<picture><source media="(max-width: 600px) and (prefers-color-scheme: dark)" srcset="docs/assets/readme/night-phone-dark.svg"><source media="(max-width: 600px)" srcset="docs/assets/readme/night-phone.svg"><source media="(prefers-color-scheme: dark)" srcset="docs/assets/readme/night-dark.svg"><img src="docs/assets/readme/night.svg" alt="A night run reads the files of a repository and turns three of five findings into issues" width="100%"></picture>
</p>

<p align="center">
The night is a good time for long, repetitive work, because nobody has to wait for it.<br>
A sweep reads the repository, a triage judges what it found, and in the morning you pick the issues you want.
</p>

<br>

<h2 align="center">An agent you can leave alone</h2>

<p align="center">
<picture><source media="(max-width: 600px) and (prefers-color-scheme: dark)" srcset="docs/assets/readme/safety-sandbox-phone-dark.svg"><source media="(max-width: 600px)" srcset="docs/assets/readme/safety-sandbox-phone.svg"><source media="(prefers-color-scheme: dark)" srcset="docs/assets/readme/safety-sandbox-dark.svg"><img src="docs/assets/readme/safety-sandbox.svg" alt="A sandbox per run. Every run gets a Docker container of its own with 4 GiB and 2 CPUs. It is thrown away after the run." width="376"></picture>
<picture><source media="(max-width: 600px) and (prefers-color-scheme: dark)" srcset="docs/assets/readme/safety-door-phone-dark.svg"><source media="(max-width: 600px)" srcset="docs/assets/readme/safety-door-phone.svg"><source media="(prefers-color-scheme: dark)" srcset="docs/assets/readme/safety-door-dark.svg"><img src="docs/assets/readme/safety-door.svg" alt="One door out. The network of a run has no route to the outside. A proxy with an allowlist is the only way out." width="376"></picture>
<picture><source media="(max-width: 600px) and (prefers-color-scheme: dark)" srcset="docs/assets/readme/safety-secrets-phone-dark.svg"><source media="(max-width: 600px)" srcset="docs/assets/readme/safety-secrets-phone.svg"><source media="(prefers-color-scheme: dark)" srcset="docs/assets/readme/safety-secrets-dark.svg"><img src="docs/assets/readme/safety-secrets.svg" alt="Secrets are caught. Every change goes through a secret scan. A run that leaked one is stopped and nothing of it is pushed." width="376"></picture>
<picture><source media="(max-width: 600px) and (prefers-color-scheme: dark)" srcset="docs/assets/readme/safety-merge-phone-dark.svg"><source media="(max-width: 600px)" srcset="docs/assets/readme/safety-merge-phone.svg"><source media="(prefers-color-scheme: dark)" srcset="docs/assets/readme/safety-merge-dark.svg"><img src="docs/assets/readme/safety-merge.svg" alt="It waits for you. A project starts with every pull request waiting for you. A change to your CI workflows is always held." width="376"></picture>
</p>

<br>

<h2 align="center">Read the code, run it yourself</h2>

CADE stands for Controlled Agent Development Engine. It is a .NET 10 worker in front of a Postgres queue that runs Claude
Code in Docker sandboxes behind an egress proxy. The technical side lives in the docs.

| Page | What it answers |
|---|---|
| **[Setup guide](docs/operations/setup.md)** | How to get from a Linux machine to the first pull request |
| **[Architecture](docs/architecture/overview.md)** | How a task moves through the worker, the sandbox and GitHub |
| **[Configuration](docs/operations/configuration.md)** | Where models, limits and the night window are set |
| **[Troubleshooting](docs/operations/troubleshooting.md)** | What a failure looks like and how to fix it |
| **[All documentation](docs/README.md)** | Every other page, with the glossary |

<br>

<p align="center">
<a href="https://cade.team"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/readme/footer-dark.svg"><img src="docs/assets/readme/footer.svg" alt="CADE, a software factory for your backlog, in your own cloud" width="100%"></picture></a>
</p>

<p align="center">
<a href="https://cade.team">cade.team</a> &nbsp;·&nbsp; <a href="LICENSE">MIT License</a>
</p>

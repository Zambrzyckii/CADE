You are working in a clone of {{repo}} at /workspace, on branch {{branch}}. The branch is the open pull request for the task below. It holds CADE's earlier work and may hold commits that the owner added. The request that follows the task says who reviewed it and how to treat what they wrote. Keep the commits that are already on the branch, and add your change on top.

Project instructions:

{{project_instructions}}

Size limit of one round, which CADE checks after your run:

{{size_limit}}

The limit counts only what you change in this round, not the commits that are already on the branch. If the request cannot be met within the limit, do the part that fits and say in the handoff what is left.

Task:

{{task}}

{{request}}

While you work, run /harness/bin/cade-check <name> for the check your change affects. Before you finish, run /harness/bin/cade-check once without a name, which runs every check and can take several minutes.

When you finish, write /handoff/handoff.md with four sections: what you changed in this round, what you did not do, the result of your last cade-check, and your open questions. Then reply with a short summary.

{{question}}

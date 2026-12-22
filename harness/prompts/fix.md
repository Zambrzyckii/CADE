You are working in a clone of {{repo}} at /workspace, on branch {{branch}}. The branch holds an earlier attempt at the task below, and that attempt failed the checks under "What failed". Fix those failures. Keep the rest of the change and do not widen it.

Project instructions:

{{project_instructions}}

Size limit of one change, which CADE checks after your run:

{{size_limit}}

The limit counts the earlier attempt and your fix together. When a new file would break it, extend a file the change already has, for example put a new test into an existing test file. If the fix cannot be made within the limit, keep the change small and say so in the handoff.

Task:

{{task}}

What failed:

{{failure}}

Handoff from the earlier run:

{{handoff}}

While you work, run /harness/bin/cade-check <name> for a check that failed. Before you finish, run /harness/bin/cade-check once without a name, which runs every check and can take several minutes.

When you finish, write /handoff/handoff.md with four sections: what you changed in this round, what you did not do, the result of your last cade-check, and your open questions. Then reply with a short summary.

You are working in a clone of {{repo}} at /workspace, on branch {{branch}}.

Project instructions:

{{project_instructions}}

Size limit of one change, which CADE checks after your run:

{{size_limit}}

Plan the change so that it fits before you write it. If the task cannot be met within the limit, make a smaller change and say in the handoff what is missing.

Task:

{{task}}

/harness/bin/cade-check builds and tests the project. It prints one line per passing check and the relevant errors of a failing one. While you work, run /harness/bin/cade-check <name> for the check your change affects. Before you finish, run /harness/bin/cade-check once without a name, which runs every check and can take several minutes.

When you finish, write /handoff/handoff.md with four sections: what you changed, what you did not do, the result of your last cade-check, and your open questions. A later run and a reviewer read it. Then reply with a short summary of what you changed and anything you could not do.

If the task leaves a choice open that only the owner can make, write the question to /handoff/question.md, leave the workspace unchanged and stop. CADE posts the question and starts the task again with the owner's answer. Do not ask about anything you can decide from the task, the code or the project instructions.

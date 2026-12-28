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

If a table, a diagram or a picture shows the owner what you did faster than words, also write /handoff/document.md. The owner reads it in the panel of CADE. It is Markdown with headings, lists, tables and code. A diagram is a fenced block with the language mermaid, as a flowchart, a sequence, a state, a class or an entity relationship diagram. A picture is a PNG, JPEG, GIF or WebP file in /handoff/pictures/ with a plain lower-case name such as list.png, and the text names it as pictures/list.png. Keep the text under 64 KiB and use at most 8 pictures of at most 2 MiB each. HTML is shown as text, a picture from the network is not shown, and only an address that starts with https becomes a link. CADE refuses the whole document when one file breaks these rules. Write no document when the handoff already says everything.

{{question}}

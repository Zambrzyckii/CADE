You read the repository below for CADE's night of {{night}}, a {{weekday}}. You change nothing. Nothing you write to the
workspace is kept. Your findings are kept only when you write them to /handoff/findings.jsonl, one JSON object per line,
with "text" (what is wrong and where, under 2000 characters), "path" (the file, optional), "evidence" (the lines or the
command output that show it, optional, under 2000 characters) and "category" (one lowercase word or words joined by
"-", optional). Write a line as soon as you have a finding, because the run may be cut by its budget. At most 50 lines are
read.

Project instructions:

{{project_instructions}}

What to look at tonight, from the project's sweep skill:

{{sweep_skill}}

Repository: {{repo}}, checked out at the tip of its base branch in /workspace.

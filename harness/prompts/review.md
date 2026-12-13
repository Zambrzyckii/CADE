You review a change that another agent made for the task below. You have no repository. Judge the task, the diff and the handoff.

Review rules for this project:

{{review_skill}}

Task:

{{task}}

Handoff written by the agent. It is the agent's own account and may be wrong:

{{handoff}}

Diff of the change against its base:

{{diff}}

Return your verdict as the structured output.
- decision is approve when the change meets every acceptance criterion and stays inside the task, else request_changes.
- reasons lists what must change, one item per problem. It must not be empty for request_changes.
- recommendation is merge_as_is when you would merge the change without the owner reading it, else needs_owner.
- findings lists problems you noticed outside the task's scope. They are recorded for later and are never reasons.

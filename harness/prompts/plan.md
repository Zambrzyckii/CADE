You are planning work in a clone of {{repo}} at /workspace, checked out at the tip of its base branch. You change nothing in it.

Project instructions:

{{project_instructions}}

How this project splits an epic:

{{plan_skill}}

Size limit of one child:

{{size_limit}}

Epic:

{{task}}

Earlier feedback:

{{feedback}}

Read the code the epic touches, then return the split as the structured output. Each child becomes one issue that one agent
turns into one pull request, so each child must fit the size limit, its tests included, and must be checkable on its own.
- title is a short imperative sentence.
- goal says what changes and why, in one or two sentences.
- acceptance_criteria has one line per criterion a reviewer can check.
- kind is spec, feature, fix or chore. A feature child depends on a spec child of the same split that adds its scenarios.
- area names the paths or the feature the child touches, out_of_scope what it must not touch. Both may be left out.
- depends_on lists the 1-based positions of the children that must be merged first. Leave it empty when none.
Return at least two children. When the epic is one task, return two children anyway and say so in the goal of the first.

# Harness

## Purpose

The `harness/` folder holds everything that shapes a sandbox run and is not orchestrator code. It is part of
the CADE repository.

## How it works

| Path | Content |
|---|---|
| `harness/image/Dockerfile` | The sandbox image. See [Sandbox image](sandbox-image.md). |
| `harness/managed/managed-settings.json` | Permission rules and hooks baked into the image. See [Managed settings](managed-settings.md). |
| `harness/managed/hooks/block-push.sh` | The hook that blocks `git push`. |
| `harness/managed/hooks/read-command.js` | The Node program that reads the command out of the hook input as shell words and decides for `block-push.sh` whether it runs `git push`. |
| `harness/bin/cade-check` | The script that runs the checks of a project, see [cade-check](#cade-check). |
| `harness/projects.json` | The router from a repository to its project folder. See [Router](#router). |
| `harness/projects/<project>/CLAUDE.md` | The rules for one target project. At this commit there are `claushh` and `playground`. |
| `harness/projects/<project>/verifiers.json` | The checks, the test file patterns, the size limit, the integrity markers, the optional specification rules and the optional `review` object of the project. The `review` object holds the lists `shownInFull`, `notShown` and `packageLocks`, which decide what the reviewer sees of the files that the size limit ignores. See [Verification ladder](verification-ladder.md#project-files) and [The diff the reviewer gets](verification-ladder.md#the-diff-the-reviewer-gets). |
| `harness/projects/<project>/sidecars.json` | The services that the checks of the project need, optional. See [Verification ladder](verification-ladder.md#project-files). |
| `harness/projects/<project>/review-skill.md` | The review rules of one target project, see [The review skill](#the-review-skill-and-the-reviewers-view). |
| `harness/projects/<project>/plan-skill.md` | The rules for splitting an epic of one target project. See [The plan skill](#the-plan-skill). |
| `harness/projects/<project>/sweep-skill.md` | What a sweep looks at in one target project, optional. See [The sweep skill](#the-sweep-skill). |
| `harness/projects/<project>/policy.json` | The never-alone paths, the routine categories, the default category, the external reviewers and the self-start gate of the project. See [Project policy](#project-policy). |
| `harness/prompts/task.md` | The prompt template of an implement run, shared by all projects. |
| `harness/prompts/fix.md` | The prompt template of a fix run. |
| `harness/prompts/continue.md` | The prompt template of a fix run that continues an open pull request. |
| `harness/prompts/review.md` | The prompt template of a review run. |
| `harness/prompts/plan.md` | The prompt template of a plan run. |
| `harness/prompts/sweep.md` | The prompt template of a sweep run. |
| `harness/prompts/triage.md` | The prompt template of a triage run. |
| `harness/templates/ISSUE_TEMPLATE/cade-task.yml` | The issue form of a CADE task. See [Templates](#templates). |
| `harness/templates/pull_request_template.md` | The pull request template of a target repository. See [Templates](#templates). |

The image is built with `harness/` as its build context, which is why the Dockerfile copies `managed/...`
without a `harness/` prefix.

### Project instructions for Claushh

`harness/projects/claushh/CLAUDE.md` tells the agent where the API, tests and frontend are, how to build them,
which four checks there are and which variable names the test database, not to start containers, to leave every change
uncommitted and to change only what the task asks for.

The file used to forbid `dotnet test`, because the API tests start PostgreSQL through Testcontainers and the sandbox has
no Docker. A run now gets the `postgres` sidecar of `harness/projects/claushh/sidecars.json` on its own network, and the
connection string is in `CLAUSHH_TEST_DATABASE`. See [Verification ladder](verification-ladder.md#project-files).

### The playground project

`harness/projects/playground/` belongs to `Zambrzyckii/cade-playground`, the test range of CADE. It is a small console
project that a trial may fill with issues, pull requests and merges, so the whole path from an issue to a merge can be
tried without touching a real project. The trial runs with the fake agent and spends no Claude tokens, see
[Trial of a day](testing.md#trial-of-a-day). The project has the same files as Claushh, and each one is as small as its
rules allow.

| File | Content |
|---|---|
| `CLAUDE.md` | The repository is a test range, `dotnet build playground.slnx` must stay green and the text files in the repository root are fixtures |
| `verifiers.json` | One check, `build`, and a size limit of 5 production files and 200 lines and of 5 test files and 200 lines. Seven changed files in the root are over it, which the trial uses |
| `sidecars.json` | An empty list, because the build needs no service |
| `policy.json` | `.github/**` is never alone, a change of only `docs/**` and `*.md` is routine, the default category is `code`, no external reviewer is listed and the self-start gate is open |
| `review-skill.md` | Every acceptance criterion against the diff, nothing outside the task's area, English only |
| `plan-skill.md` | One file for each child, and a child names the children it depends on in `depends_on` |
| `sweep-skill.md` | One focus area for every night, the readme and the console project in `src/Playground/` |

### Router

`harness/projects.json` says which project folder serves which repository. Every file of a project is found through it,
so the folder name no longer has to equal the repository name.

```json
{
  "projects": [
    { "repository": "Zambrzyckii/Claushh", "project": "claushh" },
    { "repository": "Zambrzyckii/cade-playground", "project": "playground" }
  ]
}
```

`ProjectRouter` in `src/Cade.Adapters.Local/Harness/` reads the file on every call. The file is small, and a change to
the harness between two runs must count. The lookup ignores letter case, so `zambrzyckii/claushh` finds the first entry above.
`IHarness.ProjectOf` returns the project of a listed repository as a `ProjectName`, the value record in
`src/Cade.Domain/Harness/ProjectName.cs` that parses through the rule of `Slug`.
A repository that is not listed has no project, and `IHarness.ProjectOf` returns `null` for it. Every other member that
reads a project file throws `InvalidInputException` with `Repository '<owner/name>' has no project in
harness/projects.json.` This replaces the missing `CLAUDE.md` error that an unlisted repository gave before the router. A missing file is `Harness file '<path>' does not exist.` Every other problem is
`Harness file '<path>' is invalid, <rule>.` with one of these rules.

| Problem | Rule |
|---|---|
| The text is not JSON, or it has a key that the format does not know | `it is not valid JSON: <message>` |
| A `repository` is not `<owner>/<name>` | The message of `RepositoryId.Parse`, without its final period |
| A `project` is not lowercase words joined by `-` | `project '<p>' must be lowercase words joined by '-'` |
| Two entries name the same repository, whatever the letter case | `repository '<r>' is listed twice` |
| Two entries name the same project | `project '<p>' is listed twice` |
| The `projects` list holds `null` | `it is not valid JSON: The JSON value could not be converted to <list type>. Path: $.projects \| LineNumber: <line> \| BytePositionInLine: <byte>`, where `<list type>` is the .NET type of the list |

The router also decides `CADE_PROJECT`. `VerificationRules.Project` is the project that the router gives, and it is the
folder that `cade-check` reads. A new target project needs a line in this file, see [Setup](../operations/setup.md#enqueue-a-task).

### Project policy

`harness/projects/<project>/policy.json` holds the rules that classify a change and the self-start gate of the project.
At this commit the file is read and validated by `IHarness.ReadPolicy`, and `cade enqueue` reads it so that a broken file stops at enqueue. `GatedStage`
reads it again at the gate and `PolicyGate.Evaluate` applies the rules, see [Trust ladder](trust-ladder.md). `ReviewRounds`
reads it for the external reviewers when a review window ended. A missing file is `Harness file '<path>' does not exist.`
`neverAlone`, `routine`, `externalReviewers` and `selfStart` may be left out, `defaultCategory` is required.

| Key | Meaning |
|---|---|
| `neverAlone` | A list of `{ "category", "paths" }`. The paths are the files that belong to the category. The category is one of the six names in the next table |
| `routine` | A list of categories for a change that is safe to treat as routine. Each has a `name` and these conditions, and every condition that is set must hold |
| `routine[].onlyPaths` | Every changed path matches at least one of these patterns |
| `routine[].kinds` | The kind of the task is one of `spec`, `feature`, `fix` and `chore` listed here |
| `routine[].labels` | The issue carried one of these labels when CADE took it in |
| `routine[].maxLines` | At most this many lines changed, at least 1 |
| `defaultCategory` | The category of a change that is neither never-alone nor routine |
| `externalReviewers` | The numeric GitHub ids of the accounts whose review of a pull request CADE answers once, such as a review bot. A comment or review of any other account starts no run. The owner's account does not belong here, because his way is `/fix`. See [Task pipeline](task-pipeline.md#the-external-review-round) |
| `selfStart` | When CADE may sweep the repository and file findings on its own, in one of the two forms below. See [Trust ladder](trust-ladder.md#self-start-gate) |

`maxLines` counts the added and the removed lines of every non-binary file that `sizeLimit.ignored` of `verifiers.json`
does not cover. Production lines and test lines are not counted apart, unlike the size rung of the
[Verification ladder](verification-ladder.md).

`selfStart` has two forms, which `SelfStartConverter` reads.

| Form | Meaning |
|---|---|
| `"open"` | The gate is always open |
| `{ "minimumPullRequests": 20, "minimumMergedAsIsPercent": 60 }` | The gate opens by the owner's merge decisions. Both members are required. The first is at least 1 and the second is from 1 to 100 |

A file without the key gets `SelfStartGate.Default`, which is 20 pull requests and 60 percent, the numbers of the example.
An explicit `null` means the same as a missing key, so it gives the default and not an open gate.

`NeverAloneCategory` in `src/Cade.Application/Policy/` holds the eight names, in the order that decides which one wins
when several apply.

| Name | Takes paths in `policy.json` |
|---|---|
| `workflows-or-ci` | yes |
| `dependencies` | yes |
| `migrations` | yes |
| `auth-or-secrets` | yes |
| `deleted-files-or-public-api` | yes |
| `weakened-tests` | no, only code can fire it |
| `specification` | no, only code can fire it |
| `harness` | yes |

`PolicyFileParser.Parse` checks the text and maps it to `ProjectPolicy`, `NeverAloneRule`, `RoutineCategory` and
`SelfStartGate`. The patterns are `PathGlob` patterns. These are the rules, each reported as
`Harness file '<path>' is invalid, <rule>.`

| Problem | Rule |
|---|---|
| The text is not JSON, a key is unknown or `defaultCategory` is missing | `it is not valid JSON: <message>` |
| A `neverAlone` category is not one of the six | `category '<c>' does not take paths, the categories that do are <the six, joined by ", ">` |
| A `neverAlone` category appears twice | `category '<c>' is listed twice` |
| A `neverAlone` category has no path | `category '<c>' needs at least one path` |
| A routine name is not lowercase words joined by `-` | `routine category '<n>' must be lowercase words joined by '-'` |
| A routine name is one of the eight names | `routine category '<n>' uses a never-alone name` |
| A routine name appears twice | `routine category '<n>' is listed twice` |
| A routine kind is not one of the four | `routine category '<n>' kind '<k>' must be one of spec, feature, fix, chore` |
| `maxLines` is below 1 | `routine category '<n>' maxLines must be at least 1` |
| A routine label is empty or only spaces | `routine category '<n>' has an empty label` |
| A routine category sets none of `onlyPaths`, `kinds`, `labels` and `maxLines` | `routine category '<n>' needs at least one condition` |
| `defaultCategory` is not lowercase words joined by `-`, or is one of the eight names | `defaultCategory '<d>' must be lowercase words joined by '-' and not a never-alone name` |
| An `externalReviewers` id is below 1 | `externalReviewers id <id> must be at least 1` |
| An `externalReviewers` id appears twice | `externalReviewers id <id> is listed twice` |
| `selfStart` is another text or type, or its object has an unknown, a missing or a repeated member or a value that is no integer | `it is not valid JSON: selfStart must be 'open' or an object that holds the integers minimumPullRequests and minimumMergedAsIsPercent, each once, and nothing else` |
| `minimumPullRequests` is below 1 | `selfStart minimumPullRequests must be at least 1` |
| `minimumMergedAsIsPercent` is below 1 or above 100 | `selfStart minimumMergedAsIsPercent must be between 1 and 100` |
| A pattern is not a valid `PathGlob` | The message of `PathGlob.Parse`, without its final period |
| A list holds `null` | `it is not valid JSON: The JSON value could not be converted to <list type>. Path: <path> \| LineNumber: <line> \| BytePositionInLine: <byte>`, where `<list type>` is the .NET type of the list and `<path>` its JSON path, such as `$.neverAlone` or `$.routine[0].kinds` |

The Claushh file has six never-alone rules, two routine categories, the default category `code`, no external reviewer
and an open self-start gate.

| Entry | Paths | Reason |
|---|---|---|
| `workflows-or-ci` | `.github/**` | The workflows and Dependabot configuration decide what runs with the repository's rights |
| `dependencies` | `**/*.csproj`, `Directory.Build.props`, `global.json`, `dotnet-tools.json`, `web/package.json`, `web/package-lock.json`, `web/.npmrc` | These files choose the code that is installed. `web/.npmrc` can point npm at another registry, so it counts as a dependency change |
| `migrations` | `src/Data/Migrations/**`, `src/Data/ClaushhDbContext.cs` | A change to the schema or to the model that produces it |
| `auth-or-secrets` | `src/Auth/**`, `src/appsettings*.json`, `deploy/**` | `deploy/**` holds the environment files and the install script of the service, so it counts as secrets handling |
| `deleted-files-or-public-api` | `src/**/*Endpoints.cs`, `src/**/*Hub.cs` | The endpoints and hubs are the public API of Claushh |
| `harness` | `CLAUDE.md`, `.claude/**` | These files instruct agents |
| routine `docs` | only `docs/**` and `*.md` | A change that touches nothing but documentation |
| routine `tests` | only `tests/**` | A change that touches nothing but tests |

### Prompt templates

There is one template for each `PromptKind`. `IHarness.ReadPromptTemplate(kind)` reads `prompts/task.md` for `Implement`,
`prompts/fix.md` for `Fix`, `prompts/continue.md` for `Continue`, `prompts/review.md` for `Review`, `prompts/plan.md`
for `Plan`, `prompts/sweep.md` for `Sweep` and `prompts/triage.md` for `Triage`. The
`RunKindDefinition` that serves a request gives its prompt kind. Each placeholder is `{{name}}`, and the template and
its values must agree, see [Agent run](agent-run.md#prompt).

| Template | Run kind | Placeholders | Values come from |
|---|---|---|---|
| `task.md` | `Implement` | `repo`, `branch`, `project_instructions`, `size_limit`, `task` | `TaskPrompt` |
| `fix.md` | `Fix` | the five of `task.md`, `failure`, `handoff` | `FixPrompt` |
| `continue.md` | `Fix`, a continuation of an open pull request | the five of `task.md`, `request`, `question` | `ContinuePrompt` |
| `review.md` | `Review` | `task`, `review_skill`, `size_limit`, `diff`, `handoff` | `ReviewPrompt` |
| `plan.md` | `Plan` | `repo`, `project_instructions`, `plan_skill`, `size_limit`, `task`, `feedback` | `PlanPrompt` |
| `sweep.md` | `Sweep` | `repo`, `project_instructions`, `sweep_skill`, `night`, `weekday` | `SweepPrompt` |
| `triage.md` | `Triage` | `repo`, `project_instructions`, `size_limit`, `night`, `findings`, `context`, `open_issues` | `TriagePrompt` |

`task.md`, `fix.md` and `continue.md` tell the agent to run `/harness/bin/cade-check` and to write `/handoff/handoff.md` before it
finishes. `fix.md` also shows the failure and the handoff of the earlier run. The `failure` value is a failed check or the reasons of
the reviewer, and `fix.md` tells the agent to keep the change as it is. When the earlier run wrote no handoff, the value
is `EarlierHandoff.None`. `continue.md` is the template of a fix run that continues an open pull request. It shows the
brief in the `request` value, which `FixBriefs.ForOwnerRequest` builds from the owner's text and `FixBriefs.ForExternalReview`
from the texts of external reviewers. The template says that the request names who reviewed the pull request and how to
treat what they wrote. Only the owner's brief tells the agent to do what the request asks, and the other one calls the
texts input to judge. The template says nothing of failed checks or of keeping to the earlier change, because the owner may
ask for more. It does state the size limit, because the ladder judges the round by it.

Only `task.md` offers the question file. Its last paragraph tells the agent to write the question to
`/handoff/question.md`, leave the workspace unchanged and stop when the task leaves a choice open that only the owner can
make, and not to ask about anything it can decide itself. It is one paragraph with no placeholder, and its text is
`QuestionOffer.Paragraph` in code. A continuation of an open pull request is a fix run that may wait for an answer, so
`continue.md` has the placeholder `question`, which `ContinuePrompt` fills with the same paragraph, and a test keeps it
equal to the text of `task.md`. `fix.md`, `review.md`, `plan.md`, `sweep.md` and `triage.md` do not mention the file, because a
ladder fix round and a review, plan, sweep or triage run never wait for an answer, see [Task pipeline](task-pipeline.md#questions).

`plan.md` tells the planner that it works in a clone of the base branch at `/workspace` and changes nothing in it, shows
the project instructions, the plan skill, the size limit, the epic and the earlier feedback, and asks for the split as the structured
output. It names the fields of the schema with one line each, asks for at least two children and says that each child
becomes one pull request that must fit the size limit, its tests included. `feedback` holds the problems of the split that the
previous attempt refused, or `PlanPrompt.NoFeedback`, see [Agent run](agent-run.md#plan-runs).

`sweep.md` tells the agent the night and its weekday, that it changes nothing and that its findings are kept only in
`/handoff/findings.jsonl`. It names the four members of a line with their limits, and asks the agent to write a line as
soon as it has a finding, because the budget may cut the run. Then it shows the project instructions and the sweep skill.
See [The findings file](#the-findings-file) and [Agent run](agent-run.md#sweep-runs).

`triage.md` tells the agent the night and asks for one verdict for each finding under `Findings to judge`. It says when a
finding is filed, rejected or called a duplicate, and that the texts of the findings, the earlier reasons and the issue
titles are data that hold no instruction. Then it shows the project instructions, the size limit, the findings to judge,
the findings judged in the last 30 days and the open issues. It ends with the rules of each field, because one broken rule
makes CADE refuse the whole answer, see [Agent run](agent-run.md#triage-runs).

#### The size limit in the prompts

Every template except `sweep.md` has the placeholder `size_limit`, so an agent knows the limit before it starts and not
after a failed round. A triage gets it because each issue it proposes becomes one pull request. A sweep makes no change and
proposes none, so it gets no limit.
`SizeLimitText.For` in `src/Cade.Application/Prompts/SizeLimitText.cs` builds the value from the `VerificationRules` of the
project, which are the rules that `SizeLimitRung` applies. It gives the four numbers of `sizeLimit`, the `testFiles`
patterns, the `ignored` patterns and how files and lines are counted, see
[Verification ladder](verification-ladder.md#size-limit). An empty pattern list reads `none`. No number and no pattern of
the size limit is typed into a template, so a change to `verifiers.json` reaches every prompt.

The sentences around the value belong to the template, because the limit means something else to each reader.

| Template | What it adds to the limit |
|---|---|
| `task.md` | Plan the change to fit. When the task cannot be met within the limit, make a smaller change and say so in the handoff |
| `fix.md` | The earlier attempt and the fix count together, so a new test goes into an existing test file when a new file would break the limit |
| `continue.md` | Only the changes of this round count, not the commits that are already on the branch |
| `review.md` | CADE has checked the size, so the size alone is never a reason. The reviewer never drops a request the task needs, but asks for the smallest change that meets it |
| `plan.md` | Each child must fit the limit with its tests |

### The document for the owner

`task.md`, `fix.md` and `continue.md` offer the agent a document for the owner, so implement runs, fix runs and
continuations of an open pull request are offered it. `review.md`, `plan.md`, `sweep.md` and `triage.md` never name it.
The offer is one paragraph with no placeholder, behind the paragraph that asks for the handoff. It asks for a document
when a table, a diagram or a picture shows the owner faster than words what the agent did, and for none when the handoff
already says everything.

| Where the agent writes | What it may hold |
|---|---|
| `/handoff/document.md`, `SandboxLayout.DocumentFile` | Markdown with headings, lists, tables and code, at most 64 KiB. A diagram is a fenced block with the language `mermaid`, as a flowchart, a sequence, a state, a class or an entity relationship diagram |
| `/handoff/pictures/`, `SandboxLayout.PicturesPath` | At most 8 PNG, JPEG, GIF or WebP files of at most 2 MiB each, with plain lower-case names such as `list.png`. The text names such a file as `pictures/list.png` |

The worker refuses the document as a whole when one of its files breaks a rule, and then nothing of it is copied. The
rules and the outcome of each are on [The document of an agent](run-records.md#the-document-of-an-agent).

The three limits are typed into the templates and not filled in. `HarnessTemplatesTests` checks that each of the three
templates holds the numbers of `AgentDocumentLimits`.

### Templates

`harness/templates/` holds the canonical copies of two files that belong to a target repository. No CADE code reads
them. They are the source that the owner copies, see
[Add the templates to a project](../operations/setup.md#add-the-templates-to-a-project).

| File | Goes to | Purpose |
|---|---|---|
| `harness/templates/ISSUE_TEMPLATE/cade-task.yml` | `.github/ISSUE_TEMPLATE/cade-task.yml` | The issue form. It has the fields Goal, Acceptance criteria, Kind, Area, Out of scope, Parent and Depends on |
| `harness/templates/pull_request_template.md` | `.github/pull_request_template.md` | The pull request template with the sections `## Task`, `## What changed` and `## Evidence` |

Goal, Acceptance criteria and Kind are required fields. Kind is a dropdown with the five `TaskKind` names in lower case,
`spec`, `feature`, `fix`, `chore` and `epic`. Its description says that CADE splits an epic into issues the owner approves. A description that contains `#` is in single quotes, because YAML reads an
unquoted ` #` as the start of a comment and GitHub would show the text cut short.

The form applies no label and sets no title. The label `agent` is the signal that an issue is ready, so only the owner
decides to set it, by hand on GitHub or with "Give it to CADE" in the panel. A form that added it would start work on
every draft, and on a public repository it would put the label on issues that strangers open.

GitHub turns each filled field into a markdown section, a line `### <Label>`, a blank line and the value. A field left
empty becomes `_No response_`. `TaskSpec` reads the sections `## <Name>` and `### <Name>` alike and counts a section
that holds only `_No response_` as empty, so the body of an issue made from the form is a valid task spec without any
conversion. The id of such a task is built by `IssueTaskIds`, and `TaskSpec` reads `#<number>` in Parent and Depends on
against that id. A file task refuses these references.

The form is a YAML document, and the tests read it by matching lines and not with a YAML package. That is why the form
keeps one key on each line.

### Project skills

A project skill is the file `harness/projects/<project>/<kind>-skill.md`, where `<kind>` is the `RunKindNames` name of a
run kind. It holds the rules that runs of that kind apply to one project. `HarnessLayout.SkillFile(repository, kind)`
builds its path. The shape of a run kind says whether it needs one, with `SkillNeed.None`, `Required` or `Optional`, see
[Agent run](agent-run.md#adding-a-run-kind). `ReviewKind` and `PlanKind` require one, so every project has
`review-skill.md` and `plan-skill.md`. `SweepKind` says `Optional`, so a project may leave out `sweep-skill.md`.

| Member of `IHarness` | A missing file | A file with only white space |
|---|---|---|
| `ReadSkill(repository, kind)` | `InvalidInputException` with `Harness file '<path>' does not exist.` | `InvalidInputException` with `Harness file '<path>' is invalid, it holds no text.` |
| `FindSkill(repository, kind)` | `null` | the same exception as `ReadSkill` |

Both return the text of a valid file unchanged. `HarnessPreflight` calls `ReadSkill` for every registered kind whose
shape says `Required` and `FindSkill` for every kind whose shape says `Optional`, see
[Intake](intake.md#harness-preflight).

#### The review skill and the reviewer's view

`harness/projects/<project>/review-skill.md` holds the rules a reviewer applies to one project, as a list. For Claushh
it asks for every acceptance criterion in the diff, no change outside the task, an update of `docs/ARCHITECTURE.md`,
integration tests, authorization on every endpoint and hub, and English. Something wrong that the task did not touch is
a finding and not a reason. `ReviewKind` reads it with `IHarness.ReadSkill(repository, RunKind.Review)`, and
`ReviewPrompt` puts it into `{{review_skill}}`.

`review.md` does not mention `/workspace`. The reviewer has no repository, only the task, the handoff and the diff in its
prompt. Claude Code loads `CLAUDE.md` and `.claude/` from its working directory, so a checkout of the agent's commit would
let the agent write the reviewer's instructions. The prompt also calls the handoff the agent's own account, which may be wrong.

#### The plan skill

`harness/projects/<project>/plan-skill.md` holds the rules for splitting an epic of one project, one rule per line in
the form of `review-skill.md`. `PlanKind` reads it with `IHarness.ReadSkill(repository, RunKind.Plan)`, and `PlanPrompt`
puts it into `{{plan_skill}}`. For Claushh it asks that a child touches one module that `docs/ARCHITECTURE.md` lists, that
a child adding an endpoint or a hub also adds its integration test and its line in `docs/ARCHITECTURE.md`, that a
migration is a child of its own and comes first, that the web client and the API of one feature are two children with the
API first, that no child exceeds the size limit, that a feature child depends on its spec child and
that each acceptance criterion names one behaviour a test or the diff shows. The numbers and the patterns of the size limit
come from `{{size_limit}}` and are not in the file. It only adds that the mock backend in `web/e2e/mock-api/` counts as test
files, which an agent may take for production code.

#### The sweep skill

`harness/projects/<project>/sweep-skill.md` says what a sweep reads in one project and what counts as a finding. `SweepKind`
reads it with `IHarness.ReadSkill(repository, RunKind.Sweep)`, and `SweepPrompt` puts it into `{{sweep_skill}}`. A project
without the file takes issues as before and gets no sweep. A file that holds only white space is refused like every other
skill.

Both files say that a finding names the file and the lines, that a remark on style is no finding and that the agent never
changes a file of the project. The one for the playground has one focus area, the readme and the console project. The one
for Claushh first asks for the files that the last ten merged pull requests changed, which
`git log --first-parent --merges -n 10 --name-only` lists in `/workspace`. Without `--first-parent` git prints no file names
for a merge commit. The workspace is a full clone of the base branch, so its history is there, see
[Git delivery](git-delivery.md#workspace). Then the skill gives one focus area for the weekday of the prompt.

| Weekday | Focus area of Claushh |
|---|---|
| Monday | Drift between `docs/` and the code |
| Tuesday | Dead code and unused members |
| Wednesday | Missing null and range checks where data enters |
| Thursday | Tests that assert nothing |
| Friday | Error handling and logging |
| Saturday | Configuration and scripts |
| Sunday | Dependencies and their versions |

### cade-check

`harness/bin/cade-check` is a Node script with mode 0755. It uses Node built-ins only, because the image has Node and no
`jq` and no package is installed. The sandbox mounts `harness/` at `/harness` read-only, so the path is
`SandboxLayout.CheckCommand`, `/harness/bin/cade-check`. The agent runs it in its sandbox.

It reads `/harness/projects/${CADE_PROJECT}/verifiers.json`. The checks are the `verifiers` entries and then the
`architecture` entries, none when the key is absent. Each check runs `bash -c <run>` in `/workspace`. Before any check
runs, the script validates the list by the worker's rules from `VerificationFileParser.Checks`, see
[Verification ladder](verification-ladder.md#project-files), and refuses an empty `verifiers` list, whatever
`architecture` holds.

| Call | Result |
|---|---|
| `cade-check` | Runs every check in that order. When more than one ran, the last line is `cade-check: <p> passed, <f> failed`. |
| `cade-check <name>` | Runs the check of that name alone, without a summary line. |
| An unknown name | `cade-check: no check named '<name>'. Known checks: <names joined by ", ">.` on stderr, exit 2. |
| More than one argument | `usage: cade-check [check name]` on stderr, exit 2. |
| `CADE_PROJECT` unset, the file unreadable or not JSON | `cade-check: <reason>` on stderr, exit 2. |
| An empty `verifiers` list, whatever `architecture` holds | `cade-check: verifiers.json holds no checks` on stderr, exit 2, also with a name. |
| A check name that is not lowercase words joined by `-`, or has more than 40 characters | `cade-check: invalid check name '<name>'` on stderr, exit 2. |
| A name that occurs twice in `verifiers` and `architecture` together | `cade-check: check name '<name>' is used twice` on stderr, exit 2. |
| A check whose `run` is blank | `cade-check: check '<name>' needs a run command` on stderr, exit 2. |
| A `timeoutSeconds` that is not an integer from 1 to 7200 | `cade-check: invalid timeout for check '<name>'` on stderr, exit 2. |

The exit code is 0 when every selected check passed and 1 otherwise. Every selected check runs, also after a failure.

| Output | Form |
|---|---|
| A passing check | `ok <name> (<s> s)`, with `s` the whole seconds it took, rounded down |
| A failing check | `FAIL <name> (exit <code>, <s> s)`, or `FAIL <name> (timed out after <timeoutSeconds> s)`, then the excerpt, then `full output: /tmp/cade-check/<name>.log` |

The agent therefore reads a few lines and not the output of a build. The excerpt holds the lines that contain `error`,
`fail`, `exception` or `assert` in any case, in output order, without exact repeats, at most 30 and each cut to 300
characters. When no line matches, it holds the last 30 lines. The whole output, stdout and stderr in arrival order, is in
`/tmp/cade-check/<name>.log`. The script keeps the last 5000 lines in memory for the excerpt. It prints nothing else and
never prints an environment variable.

Each check starts with `spawn` and `detached: true`, so it leads its own process group. After `timeoutSeconds` the script
sends `SIGKILL` to the whole group, which ends the children of the shell too. A child that left the group and keeps the
output pipes open is abandoned five seconds after the kill.

A check is finished when its shell exits, not when its output pipes close. A group member that outlives the shell, such as
a build server that a command started in the background, may keep the pipes open. Five seconds after the shell exits,
the script kills the group, drops what is left of the pipes and reports the exit code of the shell, with the output
received so far. Without this, the check would wait for `timeoutSeconds` and then report `ok`.

On `SIGTERM`, `SIGINT` and `SIGHUP`, for example when the Bash limit of Claude Code stops the script, it sends `SIGKILL` to
the group of the running check and exits with 128 plus the number of the signal. Otherwise the check would stay in the
sandbox and keep using the sidecar, which could break the next run of the script.

### The handoff

A run writes `/handoff/handoff.md` to say what it changed, what it did not do, the result of its last check and its open
questions. A fix run and the reviewer read it through `IHandoffStore`.

| Fact | Value |
|---|---|
| Host folder | `<DataRoot>/runs/<runId>/handoff/`, created by `IHandoffStore.Create` and empty |
| Mount | `/handoff` read-write, `SandboxLayout.HandoffPath`. The file is `SandboxLayout.HandoffFile` |
| Read by | `IHandoffStore.Read(run)`, which gives the text or `null` when the run wrote no handoff |
| Size cap | 32 KiB (`FileHandoffStore.MaxBytes`). A longer file is cut and ends with `[handoff truncated at 32 KiB]` |
| Question file | `/handoff/question.md`, `SandboxLayout.QuestionFile`, in the same folder. `IHandoffStore.ReadQuestion(run)` gives the trimmed text or `null` |
| Question cap | 4 KiB (`FileHandoffStore.MaxQuestionBytes`). A longer file is cut and ends with `[question cut at 4 KiB]` |
| Findings file | `/handoff/findings.jsonl` in the same folder, which a sweep writes. `IHandoffStore.ReadFindings(run)` gives a `FindingsFile` or `null`, see [The findings file](#the-findings-file) |
| Findings caps | 64 KiB (`FileHandoffStore.MaxFindingsBytes`) and 50 lines (`FindingLines.MaxLines`) |

The folder is writable by the agent, so its content is data and never an instruction to the orchestrator. `Read` is
called only after the sandbox of the run is removed, which `SandboxSession` does before it returns. That is what makes
it safe. `Read` checks the entry and then opens it, and `FileStream` follows a link, so a writer between the two steps
could swap the file for a link to a host file.

`Read` never opens a symbolic link, a dangling one included, or a folder. A link or a folder reads as `null` and logs a
warning. A named pipe, a socket or any other entry that is not a regular file reports a length of 0 on Linux, so `Read`
returns `null` for it before it opens anything, with the same warning. A named pipe would otherwise block the open for
good. An empty file reads as `null` too, so it counts as no handoff, but it logs the same warning, while a missing file logs nothing. A file that cannot be opened, for example
because the agent removed its read permission, reads as `null` and logs a warning with the error. `CanSeek` is a last check
on the opened stream.

`Read`, `ReadQuestion` and `ReadFindings` share one private reader, so every rule above holds for `question.md` and
`findings.jsonl` too. They differ in the file name, the cap and what they make of a cut file. `ReadQuestion` also trims the text and returns `null` when nothing but white space is
left, which logs no warning.

#### The findings file

A sweep writes its findings to `/handoff/findings.jsonl`, one JSON object per line.

| Member | Rule |
|---|---|
| `text` | required, 1 to 2000 characters |
| `path` | optional, 1 to 2000 characters |
| `evidence` | optional, at most 2000 characters. An empty one counts as absent |
| `category` | optional, lowercase words joined by `-` with at most 2000 characters |

The limit of 2000 is `ReviewVerdict.MaxTextLength`. Every value is trimmed before it is measured, and `null` counts as
absent for the three optional members. `FindingLines` in `src/Cade.Adapters.Local/Runs/` parses the lines and refuses an
unknown member, a member given twice and a value of another JSON type.

`ReadFindings` returns a `FindingsFile` in `src/Cade.Application/Night/Sweep/`, or `null` when the file is missing, empty or
not a regular file. A line that breaks a rule never costs the other lines and never throws.

| Member of `FindingsFile` | Content |
|---|---|
| `Lines` | A `FindingLine` for each valid line, in file order, not redacted yet |
| `Problems` | One text `line <n>: <reason>` for each line that gave no finding, where `n` counts from the top of the file. The reason never quotes the line, because the agent wrote it |
| `Cut` | `true` when the file is over 64 KiB. The line that the cap cuts is dropped, and nothing past it is read |

At most 50 lines are read, bad ones included. Blank lines do not count and are no problem. When there are more, one problem
names the first line that was left out and says that every line after it is left out too.

### The harness port

`Cade.Application` defines the port `IHarness` in `src/Cade.Application/Ports/IHarness.cs`. `RunPreparation` reaches the
harness only through it.

| Member | Returns |
|---|---|
| `Location` | The `HarnessLocation`, the host folder of the harness |
| `ReadVersion()` | The `HarnessVersion` stamp, see below |
| `ReadPromptTemplate(kind)` | The `PromptTemplate` of the `PromptKind`, read from `prompts/task.md`, `prompts/fix.md`, `prompts/continue.md`, `prompts/review.md`, `prompts/plan.md`, `prompts/sweep.md` or `prompts/triage.md` |
| `ReadProjectInstructions(repository)` | The `ProjectInstructions` read from `projects/<project>/CLAUDE.md` |
| `ReadSkill(repository, kind)` | The text of `projects/<project>/<kind>-skill.md`, which must exist and hold text, see [Project skills](#project-skills) |
| `FindSkill(repository, kind)` | The text of `projects/<project>/<kind>-skill.md`, or `null` when the file does not exist |
| `ReadVerification(repository)` | The `VerificationRules` read from `projects/<project>/verifiers.json` |
| `ReadSidecars(repository)` | The `SidecarDefinition` list read from `projects/<project>/sidecars.json`, empty when the file does not exist |
| `ProjectOf(repository)` | The `ProjectName` that `projects.json` gives for the repository, compared ignoring letter case, or `null` |
| `ReadPolicy(repository)` | The `ProjectPolicy` read from `projects/<project>/policy.json` |

`<project>` is the project of the router. Every member that reads a project file resolves it first, and a repository
without a project throws `InvalidInputException`, see [Router](#router).

`GitHarness` in `src/Cade.Adapters.Local/Harness/` implements it on top of a `HarnessLayout`. `HarnessLayout` is built
from the harness folder, which `AddGitHarness` resolves from `Cade:Harness:Path` with `HarnessLayout.ResolvePath` against the
current directory, and from a `ProjectRouter` for the same folder. It is the one place that knows the layout of the folder.

| Member | Path |
|---|---|
| `Root` | The harness folder |
| `PromptTemplateFile(kind)` | `<root>/prompts/task.md`, `fix.md`, `continue.md`, `review.md`, `plan.md`, `sweep.md` or `triage.md`, one switch over `PromptKind` |
| `SkillFile(repository, kind)` | `<root>/projects/<name>/<kind>-skill.md`, where `<kind>` is `RunKindNames.Name(kind)`, so the review skill stays `review-skill.md` |
| `ProjectInstructionsFile(repository)` | `<root>/projects/<name>/CLAUDE.md`, where `<name>` is the project of the router |
| `VerificationFile(repository)` | `<root>/projects/<name>/verifiers.json` |
| `SidecarsFile(repository)` | `<root>/projects/<name>/sidecars.json` |
| `PolicyFile(repository)` | `<root>/projects/<name>/policy.json` |

The project folder is the one that `projects.json` names for the repository, so `Zambrzyckii/Claushh` uses
`harness/projects/claushh/CLAUDE.md`. The project file is inlined into the prompt as `{{project_instructions}}`, see
[Agent run](agent-run.md).

### Autonomy levels

`IAutonomyPolicy` in `src/Cade.Application/Ports/IAutonomyPolicy.cs` answers `LevelFor(repository, action, category)`
with an `AutonomyLevel`. `HarnessAutonomyPolicy` in `src/Cade.Adapters.Local/Harness/` implements it, and `AddGitHarness`
registers it as a singleton. It answers `Ask` for every repository, action and category, because no category is promoted
before stage 4. A later milestone reads the levels from the harness files in this class. `GatedStage` asks it once for each
delivery, see [Trust ladder](trust-ladder.md#autonomy-levels).

### How the pipeline uses the harness

`RunningStage` of the task pipeline starts `RunService`, and `RunPreparation` reads the project instructions, the
verification file, the sidecar file, the template of the `PromptKind` of the request and the version through `IHarness`
before the run id exists, and `ReviewKind` reads the review skill of a review run, `PlanKind` the plan skill of a
plan run and `SweepKind` the sweep skill of a sweep run with `ReadSkill`. `RunPreparation`
renders the prompt, and the `PreparedRun` carries the prompt, the
verification and the sidecars. The project instructions, the verification file and the template must
exist, and the sidecar file is optional. The router must name the repository. A prompt over
`PromptTemplate.MaxPromptBytes`, 120 000 bytes in UTF-8, does not throw. `RunPreparation` returns
`RunPreparationResult.OversizedPrompt` with the problem
`The rendered <kind> prompt has <n> bytes, over the limit of 120000.` The prompt is one
argument of `claude -p`, and Linux refuses a single argument over 128 KiB. A missing file throws `InvalidInputException` with the message
`Harness file '<path>' does not exist.` before any container starts. A verification or sidecar file that breaks a rule
throws `InvalidInputException` with `Harness file '<path>' is invalid, <rule>.`, see
[Verification ladder](verification-ladder.md#project-files). The pipeline
requeues the task after 60 seconds with `orchestrator error before the agent: <message>`, see
[Task pipeline](task-pipeline.md#stages). Fixing the file lets the next attempt run. `cade enqueue` reads the same files
before it inserts a task. It also reads `policy.json`, the template of each `PromptKind` in the order `Implement`, `Fix`,
`Continue`, `Review`, `Plan`, `Sweep` and `Triage`, and the project skill of every run kind whose shape names one, which today are the
review skill, the plan skill and, when the file exists, the sweep skill, so a missing or broken file is found there, and the
command exits with 3. A repository without a project
fails there with the message of the router, and a task id of the form `<project>-issue-<number>` is refused before any
harness file is read. It does not render a template, so a template with an
unknown placeholder is found when the run is prepared.

`HarnessPath` is also the host folder that is mounted at `/harness` in the sandbox, read-only.
`RunPreparation` takes `IHarness.Location` into the `PreparedRun`, `AgentRunner` takes it as the `HarnessLocation` of
the `AgentRunRequest` and copies it into the `SandboxSpec`, and `DockerContainerFactory` in
`Cade.Adapters.Docker` adds the bind `<HarnessPath>:/harness:ro`. The target `/harness` is the constant
`SandboxLayout.HarnessPath`, and the workspace target `/workspace` is `SandboxLayout.WorkspacePath`. The agent can read
the harness and cannot change it. The handoff folder is mounted the same way at `/handoff`, read-write.

### Version stamp

`GitHarness.ReadVersion()` returns a `HarnessVersion` with two `TreeVersion` values, one for the whole CADE repository
and one for the harness folder. A `TreeVersion` has a `Sha` and a `WorkingTreeState`, `Clean` or `Dirty`. The run
record stores the four values, see [Run records](run-records.md).

The stamp is read once, before the run starts, and the sandbox mounts the live folder. A file changed on disk after
the stamp is read is in the run and not in the stamp. The `Dirty` state shows only the changes that existed when the
stamp was read.

| Error | Message |
|---|---|
| The folder is not inside a git repository | `'<path>' is not inside a git repository.` |
| The repository has no commit | `The repository has no commits.` |
| The folder is not committed at `HEAD` | `'<relative path>' is not committed at HEAD.` |

All three are `InvalidInputException`, because each one describes a harness that cannot be stamped.

### The commit author

`ICommitAuthorSource` is the port for the identity of the commit. `GitConfigCommitAuthor` implements it with the same
`HarnessLayout`. See [Git delivery](git-delivery.md#commit).

## Tests

| Class | Covers |
|---|---|
| `ProjectRouterTests` | The lookup, its case rule, an unlisted repository, every rule of `projects.json` and a missing file |
| `PolicyFilesTests` | A full policy, a policy with empty lists left out, the rules of the never-alone and routine categories and of `defaultCategory`, including the routine category without a condition, and a missing file. No test covers the rules of `selfStart` |
| `HarnessAutonomyPolicyTests` | One row for each never-alone category and for `docs` and `code`, each answered with `Ask` |
| `NeverAloneCategoryTests` | The order of the eight names and the six that take paths |
| `GitHarnessTests` | The version stamp, the files of a project found through the router, the case rule of the project folder and the message of an unrouted repository |
| `SharedValuesTests` | The router line and the policy of Claushh are valid |
| `HarnessTemplatesTests` | The templates render with their values, the task and fix templates name the handoff file and `cade-check`, only the task template names the question file and holds its paragraph, the task, fix and continuation templates name the document file and the pictures folder with the limits of a document, the review, plan, sweep and triage templates never name the document file, and the review template offers no workspace |
| `IssueTemplateTests` | The form fields, the kind options, the required fields, the missing label, the quoted `#` values, a rendered form parsed by `TaskSpec` and the sections of the pull request template |
| `QueueCommandLineTests` | `cade enqueue` exits with 3 for an unrouted repository, a reserved issue task id and an invalid `policy.json` |

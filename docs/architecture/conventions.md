# Conventions

This page states the conventions of this repository. Code that predates a rule is brought to it as it is touched. Some
examples name shapes that the code does not hold, so an example is the shape a rule asks for, not a promise that the
type exists.

## Structure and folders

- Each technology gets an adapter project of its own, and the framework that hosts an application stays in that
  application. A project is added only when a design asks for it. An interface an adapter project implements lives in
  `Cade.Application/Ports/` or a sub-folder of it. `Ports/Tasks/` holds the ports of the task queue, of the delivery
  ledger and the issue ledger and of the outbox, `Ports/Runs/` those that one run works through, `Ports/Repositories/`
  those of a repository, its lock and its workspaces, `Ports/Night/` those of the night jobs and their findings and
  `Ports/Panel/` those that only the panel reads, and the six that fit none of them are in `Ports/` itself. An internal
  seam lives with its feature (`IOutboxHandler` in `Outbox/Dispatch/`, `ILadderRung` in `Verification/Ladder/`,
  `IRunStep` in `Runs/Steps/`, the task stage interface in `Tasks/Stages/`).
- Every folder is one concern and the namespace equals the folder, in every project. The exception is `Migrations/`,
  where the migrator expects the SQL files. A folder named for a kind of type (`Names/`) is not allowed.
- Types that are the language of a port live with the feature that consumes them, not with the port (`Claim` and
  `Lease` in `Queue/Leases/`, `NewTask` in `Queue/`, `OpenDelivery` in `Delivery/`).
- `Cade.Application` has one `static partial class Log` per feature folder, in that folder's namespace. `Cade.Worker`
  has `Commands/Log.cs` and `Hosting/Log.cs`, and `Cade.Panel` has `Api/Log.cs`, `Hosting/Log.cs` and `Security/Log.cs`.
  An adapter project keeps its log methods in one root `Log.cs`. No class logs through its own `[LoggerMessage]` methods.
- `Cade.Adapters.Local` is the reference layout for an adapter.
- `Cade.Worker` has three folders. `CommandLine/` holds the argument grammar, exit codes and output. `Commands/` holds
  the three commands and `TaskFile`. `Hosting/` holds the host lifecycle and the configuration hygiene, and its
  sub-folder `Loops/` holds the hosted services, `StartupSignal` and `WorkerFailure`.
- `Cade.Panel` has three folders of C# code. `Hosting/` holds the host, its options and its hosted services. `Security/`
  holds the checks of a request, the headers of an answer, the index page, the answer to a request that fails and the
  text that a log gets for an exception. `Api/` holds the route table of the API, `GitHubLinks`, which belongs to
  no page, `Timelines/`, which the task page and the Night page share, `Commands/`, which holds the two writes and the
  offer of commands that the Decisions page and the task page share, `AgentDocuments/`, which holds the routes of a
  document of an agent, `Repositories/`, which holds the routes of the repository copy, `ItemActions/`, which holds the
  write of an action of an item and what an item takes, which the Repositories page and the Decisions page share,
  `Settings/`, which holds the two routes of the settings of the agent roles and the night run limit, and one folder for
  each page, which are `Now/`, `Decisions/`, `Agents/`, `Nights/`, `Tasks/`, `Runs/` and `Statistics/`. A page folder holds the handlers of its routes, the records of its answers and the rules
  that fill them, and the hub is in `Api/Runs/`. `Client/` holds the Angular application, see
  [The client of the panel](#the-client-of-the-panel).
- Extension order in `Program.cs` is meaningful. An extension that needs another one registered first says so with a
  guard that throws with the name of the extension to call. Host reads (environment, current directory) happen inside
  factories, never at registration.
- One type per file, and the file is named for the type. That holds for every class, record, struct, interface, enum
  and delegate, a helper of one class included. A type is nested in another type only as a case of a closed
  hierarchy, which is an abstract type whose nested types derive from it (`StageResult` with its cases).
- A folder holds at most 12 `.cs` files directly. A folder above that is split by the parts of its feature.
- A file under `src` has at most 300 lines. A class that grows past that hands one responsibility to a type of its own.
- The tests under `tests/Cade.Tests/Architecture/Readability` keep these rules, the build checks every doc comment,
  and a test in `tests/Cade.Tests/Architecture` keeps the paths that the docs name.

## Naming

| Suffix or verb | The meaning it must carry |
|---|---|
| `Result` | The value one operation hands back to its caller, as a closed hierarchy of cases when there is more than one shape (`StageResult`, `TransitionResult`, `ArchiveResult` with `Archived` and `NotArchived`, `FixPolicyResult` with `StartFix`, `Stop` and `StopOversize`) |
| `Report` | A record written after a whole pass for a log or a reader (`RunReport`, `VerificationReport`, `IntakeReport`, `SweepReport`) |
| `Outcome` | A closed enum that says how one thing ended (`RunOutcome`) |
| `Decision` | The owner's merge decision, stored in `decisions`. The reviewer never decides |
| `Verdict` | The structured answer of a review run (`ReviewVerdict`), whose first field is an `Approval`, and `FindingVerdict`, the judgement of a finding |
| `State` | Where a thing is in its lifecycle (`TaskState`, `PullRequestState`, `StateReason`). SQL keeps `status` |
| `Status` | The result of one evaluation (`CheckStatus`, `RungStatus`) |
| `Snapshot` | What the repository host reported at one moment (`IssueSnapshot`, `PullRequestSnapshot`) |
| `Spec` | What the runtime is told to build (`SandboxSpec`, `SidecarSpec`), and `TaskSpec` as the glossary's named exception |
| `Definition` | What a harness file declares, or what a run kind declares about itself (`SidecarDefinition`, `RunKindDefinition`) |
| `Document` | The JSON shape of a harness or record file, private to its adapter |
| `Rules` | A rule set a project configured in a harness file (`VerificationRules`, `IntegrityRules`). Static helpers take the plural noun (`TaskStates`, `OutboxActionTypes`, `CommentChecks`) |
| `Names` | The one wire-name table of an enum, beside the enum (`TaskStateNames`) |
| `Policy` | A decision rule, configured (`ProjectPolicy`) or fixed in code (`FixPolicy`, `OutboxRetryPolicy`) |
| `Request` | The input record of one operation (`RunRequest` and its cases such as `FixRequest`, `AgentRunRequest`, `WorkspaceRequest`) |
| `Brief` | The text handed to a fix or continuation run. The owner's `/fix` text is `Request` until it is rendered. The `Request` of an external review round is recorded already rendered |
| `Input` | The kind-specific part of a run request (`FixInput`, `ReviewInput`, `ContinueInput`) |
| `Payload` | The stored body of one outbox action. One record per kind, never a defaulted flag |
| `Handler` | Executes one outbox action type |
| `Step` | One part of a run after preparation (`IRunStep`, `StepResult`) |
| `Stage` | One part of the task pipeline, one per leased state (`ITaskStage`, `StageResult`, `RunningStage`) |
| `Rung` | One evaluation of the verification ladder. Every rung declares `public const string RungName` and `Name => RungName` |
| `Claim`, `Lease` | An exclusive hold on one stored row, and the time one worker holds a task. The worker is the lease `Holder` |
| `Store`, `Codec` | A port that persists one kind of thing, and the type that serialises one kind of thing for one store |
| `Sql` | A static type that holds the statements of one part of a feature and takes the open connection |
| `Keys` | The secret keys one adapter requires, or the idempotency keys (`OutboxKeys`) |
| `Layout`, `Location` | Where files live on disk or in the container, and a validated path that always comes from `Parse` |
| `Kind` | A closed enum of what a thing is for (`TaskKind`, `RunKind`, `PromptKind`, `ChangeKind`) |
| `Mode` | A closed enum of how one action is performed (`PushMode`) |
| `Options` | A bound configuration section, a pure DTO with `SectionName` and compact properties, validated by an `IValidateOptions<T>` class beside it. `AgentProfileOptions` serves five sections as named options, so it has `AgentSectionName`, `ReviewSectionName`, `PlanSectionName`, `SweepSectionName` and `TriageSectionName` in place of `SectionName` |
| `New*` | A record not yet stored (`NewTask`, `NewOutboxAction`) |
| `Open*` | An adjective, a thing that is still open (`OpenDelivery`). The verb forms `OpenPullRequest*` stay because `open_pull_request` is persisted |
| `Key` against `Id` | `Key` is the database row key (`TaskKey`, `IssueKey`, `FindingKey`, `JobKey`). `Id` is the domain identifier (`TaskId` slug, `RunId`, `CommitId`, `RepositoryId`) |
| `Owner` | The human who owns the target repository, or GitHub's account in `RepositoryId.Owner`. Never the worker |
| `Head` | The branch of a pull request or its tip commit (`HeadCommit`) |
| `Harness` (member) | The `HarnessLocation` that gets mounted. The version is `HarnessVersion` |
| `Task` (member) | A `TaskId` on a record about something else, or the `QueuedTask` of an attempt. A `TaskSpec` member is `Spec`, a `TaskPrompt` member is `Prompt` |
| `Read*` | Reads a file or a stored document and throws on a missing required file. `Get` and `Load` are not used |
| `Find*` | May return nothing and returns a nullable |
| `List*` | Returns many |
| noun query | Always answers (`StateOfAsync`, `ProjectOf`, `PullRequestSnapshotAsync`) |
| `Record*` | Writes a fact that happened |
| `Ensure*` | Checks a condition and throws |
| `Try*` | Returns a bool with an out value, never `null!` |
| `Apply*` | Performs an owner command or a repair |
| `Required*` | A non-null accessor on `Attempt` over an optional phase fact of the attempt (`Attempt.RequiredChanges`). It throws `InvalidOperationException` with the one message `The attempt has no <fact>, an earlier stage must record it.` |
| `RunAsync` | The main entry of a unit of work (pipeline, step, stage, runner, loop, CLI command) |
| `ExecuteAsync` | An outbox handler performing its action |
| `For` | A static factory that builds the thing for one input (`OutboxPurpose.For`, `SandboxName.For`) |
| booleans | `Is` or `Has` plus an adjective, or a verb phrase with an object, never a bare noun |
| `<Technology><Port>` | An adapter class is the technology plus the port it implements (`PostgresTaskQueue`, `LibGit2WorkspaceGit`, `GitHarness`) |
| `<Loop>Service` | A hosted service is named after the loop type it drives (`IssuePollerService`, `OutboxDispatcherService`) |
| abbreviations | `repo` only in SQL columns, templates and GitHub-facing text. `Repository` in C# |
| held, refused, ignored | "Held" means CADE paused and waits for the owner, "refused" means CADE will not perform the action, "ignored" means CADE read an input and set it aside |
| CADE, orchestrator | Text the owner reads says CADE. "Orchestrator" names the host process as opposed to the agent, in comments, outcome names and state reasons. "Factory" is not used in code |

## The error model

A failure is a bug, bad input from a human, or the world not being as CADE expected, and its base type says which.
Everything the agent writes and everything read back from storage is data, parsed into a result or thrown as stored-data
corruption, never thrown as input.

| Kind | Type | Thrown by | Caught by |
|---|---|---|---|
| Bug | `InvalidOperationException`, `ArgumentException`, `ArgumentOutOfRangeException` | Invariant checks, switch default arms | Nobody by type. The loop boundary logs it with its stack |
| Human input | `InvalidInputException : CadeException` | CLI parsing, task file, options binding and validation, harness files, secrets file, `Parse` of a value object | The command host prints it without a stack. The intake posts it as a readiness comment, or logs it and skips the ingest of the repository for that pass when the harness preflight throws it |
| World not as expected | `EnvironmentException : CadeException`, abstract, with the categories `TransientException` (retry), `StateChangedException` (a human decides), `UnavailableException` (an operator fixes the machine) and `StoredDataException(table, key, reason)` (an operator inspects the row). Named subtypes sit under a category (`PushRejectedException : StateChangedException`, `LeaseLostException : StateChangedException`, `OutboxRefusedException : StateChangedException`, `UntrustedWorkspaceException : UnavailableException`) | Adapters, at one translation seam per adapter (`GitHubCalls.Guard`, `GitCall.Run`, `DockerCalls.Guard`, the Postgres row readers). `Cade.Application` throws `OutboxRefusedException` when it refuses an outbox action, and a plain `StateChangedException` in `PullRequestPublisher.UpdateAsync` for a pull request that is no longer open and in `IssueTargetResolver` for a head with no open pull request. Ports document CADE types only | `TaskPipeline` only logs a `LeaseLostException`, maps `TransientException` to a requeue and every other category to `NeedsHuman`. `OutboxDispatcher` maps `TransientException` to a retry with backoff and every other category to a failure without retry. `MergeObserver` logs one that the epic step throws as a warning and goes on with the pass. A stage or rung catches a named category only where it turns it into a `TaskState` |
| Agent output | No exception. `T?` for "no usable output", or a closed result with the problem as a case (`PackageLockSummary.Unreadable`) | Adapters and rungs | The stage decides the `TaskState` from the case |

The two switches decide by category, whether or not the agent has started. `TaskPipeline` only logs a
`LeaseLostException`, requeues a `TransientException` after 60 seconds with `transient failure: <message>` and sends any
other `EnvironmentException` to `needs_human` with the message alone.
`OutboxDispatcher` retries a `TransientException` with the backoff of `OutboxRetryPolicy` and fails any other
`EnvironmentException` at once. For an exception that is no `EnvironmentException`, the pipeline sends the task to
`needs_human` with `orchestrator error: <message>` once the agent has started and requeues it with
`orchestrator error before the agent: <message>` before that, and the dispatcher retries it with backoff.

Two companion rules. A lookup by key returns `T?` and nothing else. A command that may be refused or may find the state
moved on returns one closed record (`TransitionResult`, `OutboxWriteResult`), never `bool`, `int` or two nullables.

## Comments

- C# and TypeScript code has no `/* */` comment and no comment at the end of a line of code. By default a comment
  is deleted. What stays has one of two forms. A comment of one line of text is a plain `//` comment that stands
  alone on its line. A comment of two or three lines of text is a doc comment on the declaration it belongs to, `///`
  in C# and `/** */` in TypeScript.
- A comment stays only where a caller or an editor of the member would make a mistake without it. That is a
  condition that must hold before the call, a result or an exception that a caller would not expect, what `null`, a
  unit or an inclusive end means, and an order, a number or an unused result that looks like an error. Two more
  cases are allowed, the rule by which a predicate or a filter lets a value pass, and what a block of settings that
  is handed to a foreign library is for. A sentence that says what the member does or returns in the normal case
  goes, even when it is true.
- A comment never holds a sentence that restates a name or a signature, a narration of the lines below, the
  mechanics of another layer (a port names no column and no statement of its adapter), who calls the member, or a
  rule that a test pins by its name, because the red test warns by itself. What a page under `docs/` states is not
  repeated either, with one exception. A sentence that the second point lets stay stands at the member as well.
- A doc comment is one `<summary>` and nothing else, with two or three lines of text and one sentence per line. A
  comment whose text fits in one line is a `//` comment and never a doc comment. Two `//` comments never stand on
  lines in a row, because two lines of text are a doc comment. Another member is named with `<see cref="..."/>` in
  a doc comment, which the build checks, and by its plain name in a `//` comment. A fact about one parameter of a
  positional record is a sentence of the comment of the record.
- A `//` comment stands above a declaration, or inside a body directly above the statement or the part of an
  initializer it speaks of. A doc comment stands only above a declaration, so a fact of two or three lines about
  one statement inside a body stands in the doc comment of that member and names the statement.
- The full contract of a port stands on the page under `docs/architecture/` of its feature, one rule per sentence.
  The member of the port keeps only what the second point lets stay.
- A magic number that carries a fact is a named constant with the fact in its name (`ContinuationByteMask`,
  `VerdictKeyCount`).
- A comment that marks a mutable member, a flag or a test hook as a necessary evil is a signal to redesign, not to keep.
- Every file under `scripts/` and `harness/`, the Dockerfile and both JavaScript files included, opens with one header
  (what, called by, inputs, exit codes or output lines). Inside, a comment only where the "why" is not visible. A rule
  set mirrored from C# is stated once in the header as a numbered list that matches the docs page.

## Statements

- A lambda does not start a line of an argument list. It stands on the line of its call, or it gets a name, as a
  variable above the call or as a method.
- A condition does not continue on a next line with `||` or `&&`. It is split into checks that return one after
  another, or its parts get names.
- An arm of a switch expression starts its pattern and its result on one line, and a pattern does not continue on a
  next line with `or`, `and` or `when`. An arm that does not fit calls a method named for its case.
- An object with more than one nested `new` is built in named steps, or its parts are set apart by blank lines.
- A run of statements is set apart by blank lines into the steps it takes.
- A test in `tests/Cade.Tests/Architecture/Readability` keeps the first three points for the projects of
  `ProjectRules.All`, and no test keeps the last two. The filter of a `catch` may start the line below its `catch`,
  because it is no part of a pattern.

## Construction

- Required facts are positional parameters. `init` without `required` is allowed only for an optional member with a
  meaningful default. A member with no default is `required` or positional.
- A concept with variants is a sealed record hierarchy and the code pattern-matches on the subtype. A discriminator enum
  exists only where a value is stored, at the codec.
- An either-shaped result (exactly one of two things) is two cases, never two nullables and a comment.
- A correlated pair of nullables is one optional sub-record whose members are non-nullable (`FileChange.Rename?`,
  `PullRequestLink?`).
- A single-string value record follows one template. It has a private constructor, `Value`,
  `private static bool Follows(string value)`, `Parse` throwing
  `InvalidInputException("<Kind> '<value>' is invalid, <rule>.")`, `TryParse(value, out record, out rule)` only where a
  caller needs it (`TaskId`, `TaskTitle`, `PictureName`, `CommitId`, `OwnerLabel`), `ToString` returning `Value`. A record
  whose rules each keep their own message has `private static string? RuleBrokenBy(string value)` in place of `Follows`,
  which returns the broken rule or null (`TaskTitle`, `PathGlob`, `AgentBranch`). A record with no rule has no `Follows`
  and no `Parse`, and its `For` factories are its only builders (`SandboxName`, `RunNetworkName`). The nineteen records
  that follow the template are `TaskId`, `RunId`, `CommitId`, `BranchName`, `RepositoryId`, `AgentBranch`, `SecretKey`,
  `WorkspaceLocation`, `TaskTitle`, `ProjectName`, `ImageReference`, `PathGlob`, `SandboxName`, `RunNetworkName`,
  `HarnessLocation`, `HandoffLocation`, `WritableLabel`, `PictureName` and `OwnerLabel`.
  A positional record with no rule stays only for free text.
- A constructor or factory call with more than five arguments, or with two adjacent arguments of the same type, names
  every argument.
- Enums are multi-line with a trailing comma. A class whose constructor only stores dependencies uses a primary
  constructor. Member order is constants, static fields, instance fields, public members in the order a caller uses
  them, private helpers in first-call order, the cases of a closed hierarchy last.
- Lines are at most 130 characters. In a validation, the predicate and the message sit on separate lines.
- Every enum stored in a column of its own has a `<Enum>Names` table beside it, which gives each value one name. The
  SQL in the C# code of the Postgres adapter holds no quoted state, kind, status or action word. Every such value is a
  Dapper parameter whose value comes from its name table. The outbox statuses, the action and proposal words of a
  decision and the decision words of a split and a filing have no enum, and their tables are `OutboxStatusNames` and
  `DecisionNames` in the adapter.

## Text and posted comments

- A text in `Cade.Application` is flattened to one line or cut to a size through `Text` in
  `src/Cade.Application/Text.cs`. `OneLine` turns every control character into a space, `FirstLine` keeps the first
  line up to a number of characters, `Shorten` cuts to a number of UTF-8 bytes with its marker `[cut at <n> bytes]`
  included, and `WholeLines` keeps whole lines within a number of bytes and adds the caller's marker line past that
  number. `Shorten` has no marker parameter, so its marker can only name the budget it cut to. `PullRequestBody`,
  `FixPolicy`, `FixBriefs`, `ReviewDiff`, `ReviewingStage`, `RunningStage`, `FindingIssues`, `TriageEntries` and
  `RunEventPublisher` call it.
- A cut or a flattening with a rule that `Text` does not have stays with its type. `CommentText.Cut` keeps the room of
  its marker inside the budget, `PullRequestBody` keeps the room of its `and <n> more files` line inside the budget of
  the change list, `OutputTail` keeps the end of a check's output and `ItemList` turns `|` and line breaks into `?`.
- A comment built around one part of untrusted text fits that part through `CommentBudget.Fit` in
  `src/Cade.Application/Intake/PostedComments/CommentBudget.cs`, so that the comment stays within
  `CommentText.MaxBytes`, above which `PostCommentHandler` refuses it. The composer passes a function that builds the
  comment with the part cut to a given room by `CommentText.Cut`. `GateComment`, `QuestionComment`, `ReadinessComment`
  and `WorkflowHoldComment` fit their part this way, and so does `EpicLifecycle` for the titles of the children that are
  not confirmed as opened. Two comments with untrusted text have a bound of their own. `FailureComment` cuts each of its
  parts to the same limit and keeps a halving of its own, see [Comment budget](intake.md#comment-budget). The reply of
  `OwnerCommands` to an unknown command quotes the first word of the owner's comment, which is at most
  `OwnerComment.MaxTextBytes` of 8 KiB, because `OwnerComment.Parse` gives `InvalidComment` for a longer comment.
- A stage prepares the comment it writes with a transition, and `PostCommentHandler` checks it. When the secrets load,
  the stage passes the comment to `CommentDraft.Prepare` in `src/Cade.Application/Outbox/Comments/CommentDraft.cs`, which
  redacts it with the secret set and runs `CommentChecks.Check`, the check of the handler. When that check refuses the
  redacted comment, `Prepare` gives the stage's withheld comment with the reason of the refusal, which never holds the
  comment. Because both run the same check, the handler refuses a prepared comment only when the secrets changed in
  between, and the task does not wait for a comment that was never posted. `RunningStage` prepares the question and
  `GatedStage` the comment of a held workflow change.

## The client of the panel

- Components are standalone and hold their state in signals, and there is no zone. An input is declared with `input()`,
  and a template uses the control flow blocks `@if` and `@for`.
- One component per file. A selector has the prefix `cade`, and only the root is `app-root`. A file is named after what
  it holds, such as `back-link.ts`, without a suffix for the kind of thing. The indent is two spaces.
- A folder is one concern, which is `api/`, `shared/`, one page, or one part that several pages share, such as
  `markdown/`.
- The types of the answers of the panel stand in `api/answers.ts` and, for the Repositories page, in
  `api/repository-answers.ts`. A type that only describes what one function or service gives stands in its file, as `Feed`
  in `run-feed.ts`.
- A text is bound with `{{ }}` or `[textContent]`. Nothing sets HTML.
- No template has a `style` attribute, because the content security policy forbids it. A fixed offset is a class in
  `overrides.css`, and a value that changes is a style binding such as `[style.--c]` or `[style.width.%]`.
- The global styles are `src/styles.css` and the files beside it, and `angular.json` lists them in the order in which the
  build joins them. A rule goes in the file that holds what it styles. `styles.css` holds the tokens, the elements, the
  buttons, the chips and the frame of the panel, `repositories.css` the rules of the page Repositories and `settings.css`
  those that only the page Settings uses. `overrides.css` stays last and takes what has to win over the other files, such
  as offsets, narrow windows, roles and states.
- A class is used under its name and is not restyled for one page, and a component has no styles of its own.
- A button that only leads somewhere is a link with the classes of the button.
- Nothing is loaded from another host.
- The Angular packages, TypeScript, SignalR, `marked` and the Mermaid packages have exact versions in `package.json`, and
  `package-lock.json` pins the rest.

## Scripts

- Strict mode is chosen per script and `scripts/lib/common.sh` is sourced, never executed. Errors go through `die` and
  `usage` and warnings through `warn`, which prefix `${0##*/}:`. Nothing else writes to stderr.
- Checks report through `scripts/lib/checks.sh` as `ok <name>` and `FAIL <name>: <detail>`, one line per check, the
  script keeps running after a failure, the exit code is the failure flag. Exit codes are 0 for pass, 1 for a failed
  check, 2 for wrong arguments.
- A pattern is used only through a name. Either a predicate function whose one-line comment gives an accepted and a
  rejected example, or a `readonly` variable whose comment is a table.
- Constants are `readonly UPPER_SNAKE` at the top of the file. Locals are lower case. A global that helpers assign is
  upper case and declared in one block whose comment names the functions that write it.
- Every script's `main` starts with `require_argument_count <min> <max> <usage>`.
- The library is grouped by concern, as `common.sh`, `shared-values.sh`, `docker.sh`, `checks.sh`, `secrets.sh`,
  `image-probes.sh` and `push-hook.sh`. The seven scripts stay at the top level with their names.
- JavaScript files use strict mode, single quotes and the same header. The push hook's decision lives in
  `read-command.js`, which owns the parsing, and `block-push.sh` only runs it.

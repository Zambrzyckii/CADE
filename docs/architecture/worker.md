# Worker

## Purpose

The worker host is what keeps CADE running between commands. Four hosted services run beside each other. The queue
slots claim tasks and run them through the task pipeline, the reaper takes back tasks whose worker died, the outbox
dispatcher delivers the pushes and pull requests that the pipeline wrote, and the merge observer records which of those pull
requests were merged or closed and starts the fix round of an external review. A fifth service, the issue poller, runs only when a repository is configured under
`Cade:Intake:Repositories`. It turns the owner's issues into tasks, see [Intake](intake.md). A sixth service, the night
loop, runs under the same condition. Inside a window of the night it sweeps each of those repositories for problems and
judges what it found, see [Night loop](#night-loop). A seventh service, the repository copier, runs when a repository is
configured and `Cade:RepositoryCopy:PollSeconds` is above 0. It copies the issues, pull requests and labels of each of
those repositories into the database, see [Repository copy](repository-copy.md). Before the first claim, a
startup sweep clears what a dead worker left on the host. The loops are in `src/Cade.Application/Queue/` and its
sub-folder `Recovery/`, `src/Cade.Application/Outbox/Dispatch/`, `src/Cade.Application/Intake/`, `src/Cade.Application/Night/`,
`src/Cade.Application/RepositoryCopy/` and `src/Cade.Application/Delivery/`, and the hosted services that call them are in
`src/Cade.Worker/Hosting/Loops/`. `cade worker` runs them, see [Overview](overview.md#the-commands). The queue is
described in [Task queue](task-queue.md), the pipeline in [Task pipeline](task-pipeline.md) and the outbox in
[Outbox](outbox.md).

## How it works

```mermaid
flowchart TD
    subgraph Host[Worker host]
        QS[QueueWorkerService] --> SW[StartupSweep, once]
        SW --> SL[QueueWorker slots, one per Concurrency]
        SL --> K[LeaseKeeper per attempt]
        SL --> P[TaskPipeline]
        RS[ReaperService] --> RP[Reaper]
        OS[OutboxDispatcherService] --> D[OutboxDispatcher]
        MS[MergeObserverService] --> MO[MergeObserver]
        IS[IssuePollerService, with a repository] --> IP[IssuePoller and its six jobs]
        NS[NightLoopService, with a repository] --> NL[NightLoop]
        SW -->|StartupSignal| NS
        CS[RepositoryCopierService, with a repository and a poll time] --> RC[RepositoryCopier]
    end
    SW -->|remove sandboxes| DK[Docker]
    SW -->|archive folders, delete git directories| FS[Data root]
    SL -->|claim, transition, requeue| DB[(Postgres)]
    K -->|renew the lease| DB
    RP -->|take back expired leases| DB
    D -->|claim and complete actions| DB
    D -->|push, open pull request| GH[GitHub]
    MO -->|list open deliveries, record merged or closed, record review rounds| DB
    MO -->|read pull request state and external reviews| GH
    IP -->|list and read issues| GH
    IP -->|enqueue tasks, close tasks| DB
    IP -->|write comment and label actions| DB
    NL -->|run a sweep and a triage| DK
    NL -->|write jobs, findings and verdicts| DB
    NL -->|list open issues| GH
    RC -->|list items, labels and checks| GH
    RC -->|write the repository copy| DB
```

Before the host and its loops start, `cade worker` applies the database migrations and then records the five values that
its file gives each agent role, see [Role settings](role-settings.md#the-start-of-the-worker).

`AddWorkerLoops(IConfiguration)` in `src/Cade.Worker/Hosting/WorkerServiceCollectionExtensions.cs` registers `QueueWorkerService`,
`ReaperService`, `OutboxDispatcherService` and `MergeObserverService`, in this order, as hosted services, and `WorkerFailure` and `StartupSignal`. It
adds `IssuePollerService` and then `NightLoopService` after them when `Cade:Intake:Repositories` has at least one entry,
and `RepositoryCopierService` behind those two when `Cade:RepositoryCopy:PollSeconds` is above 0 too. `AddCommand` calls it only for
the command `worker`, so `enqueue` and `retry` start no loop. It also sets `HostOptions.ShutdownTimeout` to
60 seconds, so a stopping worker has time to hand its tasks back. `AddCadeQueue` in `Cade.Application` binds and
validates `QueueOptions` and `DeliveryOptions` and registers `QueueWorker`, `Reaper`, `StartupSweep`, `EpicLifecycle`,
`ReviewRounds` and `MergeObserver`. `AddCadeIntake` binds
and validates `IntakeOptions` and registers `IssueIngest`, `IssueClosures`, `FindingVerdicts`, `FailureReports`,
`LabelRepairs`, `OwnerCommands` and `IssuePoller`, which runs its pass through the other six. `AddCadeRepositoryCopy` binds and
validates `RepositoryCopyOptions` and registers `RepositoryCopier`. `AddCadeApplication` binds and
validates `NightOptions` and registers `NightLoop` with `SelfStartCheck`, `SweepRuns`, `TriageRuns` and `FindingFiling`. The
queue services read their intervals from `QueueOptions`, `IssuePollerService` reads its interval from `IntakeOptions`,
`NightLoopService` from `NightOptions` and `RepositoryCopierService` from `RepositoryCopyOptions`. All of them use the system clock for every wait, never the
`TimeProvider` of the application.

### Slots and leases

`QueueWorkerService` runs `StartupSweep` once and then starts `Concurrency` slots with `Task.WhenAll`. A sweep that throws
is not rethrown. The service records the exception in `WorkerFailure` and returns, so the host does not log it with a
stack trace of its own and no slot starts. Each slot is one
call of `QueueWorker.RunSlotAsync(slot, stopping)` and repeats these actions until the stop token is cancelled.

1. It calls `ITaskQueue.ClaimAsync` with the holder `<machine>:<pid>:<slot>` and a lease of `LeaseSeconds`.
2. When no task is claimable, it waits `PollSeconds` and tries again.
3. For a claim, it opens the log scope `Task <task id> attempt <n>` and starts a `LeaseKeeper`.
4. It runs `TaskPipeline.RunAsync` with the token of the keeper and logs the state the task was left in, or a lost lease.
5. It claims the next task at once.

`LeaseKeeper` renews the lease every `RenewSeconds` with a `PeriodicTimer`, so the lease does not depend on how long a
run takes. Its token is cancelled when the stop token is cancelled or when a renewal throws `LeaseLostException`, and
only the second case sets `Lost`. A stop does not end the renewals. The keeper renews until the slot disposes it, so the
lease holds while the attempt hands the task back, which can take up to the shutdown timeout. The pipeline gets the token of the keeper and not the stop token, so a lost lease
stops the attempt the same way a stop does. The pipeline then finds the lease lost on its next write and returns
`null` without writing, see [Task pipeline](task-pipeline.md#cancellation-and-lost-leases). A renewal that fails for
another reason, such as a database error, is logged as a warning and tried again at the next tick. The lease is still
held until it expires.

A stop cancels the token of every attempt. The pipeline hands the task back as `queued` with the reason
`attempt cancelled`, unless the run had already settled an outcome, which is written as usual. The pipeline uses
`ITaskQueue.RequeueAsync` with `spendsAttempt` false, which raises `max_attempt` by one, so a stop spends no attempt and never sends the task
to `needs_human`. A lease that expires after a crash or `kill -9` still counts as an attempt, because the reaper cannot
tell it from any other expiry. Every slot returns once its attempt is handed back.

A stop of one task is something else and leaves the worker running. `ITaskQueue.StopAsync` moves the task to
`needs_human` and takes its lease away, see [Task queue](task-queue.md#stop). The worker learns of it at its next renewal
or at its next write of the task. A renewal that finds the lease lost cancels the token of the keeper, so a run under way
ends as `Cancelled` and its sandbox is removed. The pipeline writes nothing more to the task or the outbox, and the slot
claims the next task.

An exception that leaves an attempt is logged as `Queue slot <n> failed and goes on`, and the slot waits `PollSeconds`
before it claims again, so one failing task does not stop the worker or spin it.

### Polling services

`ReaperService`, `OutboxDispatcherService`, `MergeObserverService`, `IssuePollerService`, `NightLoopService` and
`RepositoryCopierService` derive from `PollingService` in `src/Cade.Worker/Hosting/Loops/PollingService.cs`, which runs the
same loop for all six. Each
service passes the name of its loop, its wait and its logger to the base, and its `TickAsync` runs one pass of the type
it drives. Each service reads its interval once, in its constructor. The loop runs the first tick as soon as the host
starts the service and waits after every tick, so a wait runs from the end of one tick to the start of the next. An
`OperationCanceledException` after the stop was requested ends the loop without a log line and without a wait. Any other
exception is logged as `The <loop> loop failed and goes on`, with the loop name `reaper`, `outbox dispatcher`,
`merge observer`, `issue poller`, `night loop` or `repository copier`, and the loop waits before it ticks again, so one failed tick neither
stops the worker nor makes it spin. A stop during the wait ends the loop. `WaitAfter(failed)` gives the wait after each
tick. It is the wait the service passed, whether the tick failed or not, and only `ReaperService` overrides it.

### Reaper

`ReaperService` calls `Reaper.ReapOnceAsync` once per tick and waits `ReaperPollSeconds` after a call that succeeded. The
call runs `ITaskQueue.ReapAsync`, logs one line for each task it took back with the state it is in now and returns the
count, see [Task queue](task-queue.md#reaper). Every worker runs a reaper, and the queue statement lets only one of them
take a task. A failure is logged and the next call waits `PollSeconds`, the wait that the override of `WaitAfter` gives
after a failed tick.

### Outbox dispatcher

One tick of `OutboxDispatcherService` calls `OutboxDispatcher.DispatchOnceAsync` until it returns `false`, which means no
action was due, and the loop then waits `PollSeconds`. A failure is logged and the loop goes on after the same wait. A
stop cancels a handler that is running. The claim transaction is rolled back, so the action stays pending and a later
run repeats it, which the handlers allow, see [Outbox](outbox.md).

### Merge observer

`MergeObserverService` calls `MergeObserver.ObserveOnceAsync` once per tick and waits `MergePollSeconds` after each pass. A
pass has four parts, the open pull requests (steps 1 to 3), the epics (step 4), the external reviews (step 5) and the
blocked tasks (step 6).

1. It reads `IDeliveryLedger.OpenDeliveriesAsync`, the tasks whose pull request is open. With none, the pass skips steps 2
   and 3 and does not load the secrets.
2. For each delivery it asks `IRepositoryHost.PullRequestSnapshotAsync` for the state of the pull request. The GitHub
   adapter reads the pull request with Octokit inside `GitHubCalls.Guard`, see
   [Git delivery](git-delivery.md#failures-of-github). It returns `Merged` when GitHub says it is merged, `Closed` when it is
   closed without a merge, and `Open` otherwise. The state also holds the names of the labels of the pull request, which
   the same `PullRequest.Get` returns.
3. For `Merged` and `Closed` it calls `IDeliveryLedger.RecordPullRequestStateAsync` with one `remove_labels` action for
   `agent:awaiting-owner` on the pull request, purpose `finished`, so a finished pull request loses the label, and logs
   one line. Recording a close moves no dependent. Step 6 parks the dependents.
   `Open` does not change the merge state, and the next pass asks
   again. It repairs the label `agent:awaiting-owner` of the open pull request, see below.
4. It calls `EpicLifecycle.ObserveAsync` once, also when no delivery is open. That writes the action that closes the issue
   of an epic whose children are all merged, or else one comment on the epic for each child closed without a merge and one
   for the children that are not confirmed as opened, and logs a line for each action it wrote, see
   [Task pipeline](task-pipeline.md#the-end-of-an-epic). It runs after step 3, so a merge recorded in this pass counts.
   An `EnvironmentException` of this step, such as the `StoredDataException` for a stored split that cannot be read, is
   logged as the warning `Could not observe the epics: <message>` and the pass goes on with step 5. The step is one unit,
   so one such split stops the work on every epic in each pass until an operator repairs its row. The secrets are loaded
   only to redact the message. When they cannot be loaded, the warning holds
   `reason redacted because the secrets could not be loaded` instead. Any other exception of this step, such as an
   `InvalidOperationException` for a bug or an Npgsql error of a query, ends the pass.
5. It calls `ReviewRounds.ObserveAsync` once. That asks `IDeliveryLedger.ClosedReviewWindowsAsync` for the delivered tasks
   whose window for external review ended and was not read yet. A task whose attempt has a `post_command` action that is
   `pending` is not among them. For each one it reads `externalReviewers` of the project policy. Without a reviewer it does
   nothing. Otherwise it reads the comments of the pull request, and when a `/fix` of
   the owner waits there it logs one line and leaves the window for a later pass. Else it reads the reviews and the review
   comments too, records the round, which may queue the task again, and logs one line. A record that answers `FixWaits`
   writes nothing and logs the line of a window that is left, see
   [Task pipeline](task-pipeline.md#the-external-review-round). It runs after step 3, so a pull request that this pass
   recorded as merged or closed gets no round. A failure for one window is logged as a warning with the secrets redacted,
   and the pass goes on with the next window. Whether a window ended is decided with the `TimeProvider` of the
   application.
6. It calls `IDeliveryLedger.ParkBlockedTasksAsync` once, also when no delivery is open, and logs a line for every task that
   it moves to `needs_human` because a task it depends on was closed without a merge, with or without a pull request, see
   [Task queue](task-queue.md#dependencies-and-merges). This is the one path
   that parks a dependent and logs it. It takes a dependent that was `queued` when step 3 recorded the close in the same
   pass, and it catches a dependent that `cade retry` queued again or that was enqueued after the close was recorded.

The repair of the label uses what the pass has already read. `OpenDeliveriesAsync` returns the state, the attempt and the
`state_since` of each task, and the state of the pull request holds its labels. The observer skips a task in a leased state
or in `delivering`, because the pipeline is about to change its labels itself. For any other state it compares the label
with the task and writes one action through `IOutboxStore.EnqueueForTaskAsync` on the number of the pull request.

| State of the task | Labels of the pull request | Action | Purpose |
|---|---|---|---|
| `delivered` | lacks `agent:awaiting-owner` | `add_labels` | `restore-pr-<epoch>` |
| any other settled state, for example `queued` after `/fix` | carries `agent:awaiting-owner` | `remove_labels` | `clear-pr-<epoch>` |

`<epoch>` is `state_since` in Unix seconds. The outbox call checks the state and the attempt again under the lock of the
task row, so a repair never follows a state the task has left, and the key holds the epoch, so it runs at most once for
each waiting period. The gate labels are not repaired, see [Intake](intake.md#label-repair).

The pass returns the number of deliveries recorded as merged or closed. A pull request that is reopened after its close
was recorded is not observed again, because only tasks whose `merge_state` is `open` are read. A failure for one delivery, such as a network
error or a missing pull request, is logged as a warning with the secrets redacted and without the exception object. The
GitHub adapter has turned it into a `TransientException`, an `UnavailableException` or a `StateChangedException`, so the
warning holds the message of CADE, such as
`GitHub answered 404 for <owner>/<name>#<number>, which does not exist or is gone.`, and not the text of Octokit. The
pass goes on with the next delivery, and the failed one is tried again at the next pass. Any failure that
the pass does not log itself ends it. Examples are an unreachable database, a bug in the epic step, and unreadable secrets
while a delivery is open or a review window waits to be read. The service logs it with its stack as
`The merge observer loop failed and goes on` and waits `MergePollSeconds` before the next pass. A stop ends the pass
at once and is not logged.

What the delivery ledger writes for each result, and why a merge counts as "merged as is" only when the head equals the reviewed
commit and the owner applied no `/fix`, is in [Task queue](task-queue.md#dependencies-and-merges). The delay of a minute costs nothing, because a merge
is a human action.

### Issue poller

`IssuePollerService` calls `IssuePoller.PollOnceAsync` once per tick, starting with a pass at once, and waits
`Cade:Intake:PollSeconds` after each pass. The pass reads the owner's issues, queues the ready ones, comments on the
others, closes the tasks of closed issues and records the owner's verdict on the issues filed for a finding, see [Intake](intake.md#how-it-works). A failure that ends a pass, such as
an unreadable token user, is logged as `The issue poller loop failed and goes on`, and the loop waits the same interval.
A failure of one repository is handled inside the pass. A stop ends the pass at once and is not logged.

### Night loop

`NightLoopService` calls `NightLoop.TickAsync` once per tick and waits `Cade:Night:PollSeconds` after each tick. Its first
tick waits for `StartupSignal`, which `QueueWorkerService` completes when the startup sweep succeeded. The sweep removes
every sandbox on the host, so a night run that started earlier would lose its own. When the sweep fails, nothing completes
the signal, the worker stops and the stop ends the wait.

Every tick first ends the jobs that an earlier tick left without an outcome, see below. Outside the window it does nothing
more. Inside it, `NightLoop` goes through `Cade:Intake:Repositories` in configuration
order and gives each repository one night. The night is a row of the table `jobs`, and the row is written before anything
else happens.

```mermaid
flowchart TD
    T[Tick] --> I[End every interrupted job as failed]
    I --> W{Inside the window?}
    W -->|no| X[Nothing more]
    W -->|yes, for each repository| O[OpenAsync writes the job or finds it]
    O -->|it was there| X2[Skip the repository]
    O -->|written now| P{Harness preflight}
    P -->|refused| FP[preflight_failed]
    P -->|passed| S{sweep-skill.md there?}
    S -->|no| FS[no_sweep_skill]
    S -->|yes| G{Self-start gate, recorded on the job}
    G -->|closed| FG[gate_closed]
    G -->|open| L1{Window open and caps free?}
    L1 -->|no| FL[window_ended or cap_reached]
    L1 -->|yes| SR[Sweep run, then its findings are stored]
    SR --> U{Untriaged findings?}
    U -->|no| E[done, or failed when a run failed]
    U -->|yes| L2{Window open and caps free?}
    L2 -->|no| FL
    L2 -->|yes| TR[Triage run, then its verdicts are stored]
    TR --> E
```

`NightWindow.For` finds the window that contains the current time. The start belongs to the window and the end does not. A
`WindowStart` after `WindowEnd` makes a window that crosses midnight. The night is the local date of the start, so a tick
at 02:00 in a window from 22:00 belongs to the night of the day before.

Two limits are checked before the sweep and again before the triage. A night without an untriaged finding ends before the
second check. The open issues for the triage are listed on GitHub only after it, so a failure of that list never hides the
outcome of a limit. A triage that passed the check just before the end of the window can therefore start a moment after it.

| Limit | Outcome |
|---|---|
| The window has ended | `window_ended` |
| The runs started in this night are at `MaxRunsPerNight`, or their cost is at `MaxCostUsdPerNight` | `cap_reached`, with the key of the cap in the reason |

The caps count what was started and not what was recorded. `NightRuns` in `src/Cade.Application/Night/JobRuns/NightRuns.cs` starts
both kinds of run. It asks once for the values of the role of the run, see [Role settings](role-settings.md#a-night).
Right before the run it adds one run and the whole budget of those values to `runs_started` and `cost_usd` of the job,
and it hands the same values to `RunService`. Nothing runs when the read or that write fails. After the
run it replaces the budget with the cost that the run reported. When that second write fails, it logs a warning and the
night goes on, so what the run has paid for is still stored.

| Run | What stays on the job |
|---|---|
| It reported a cost, whatever its outcome and also when its record could not be saved | the cost |
| It reported none, for example because it timed out, was stopped or died with the worker, or its cost could not be written | the budget |
| It did not start, because its prompt is over the limit | no cost, and the run still counts |

`IJobLedger.NightTotalsAsync` adds up both columns over the jobs of every repository of the night. The
limits decide only whether a run may start. A run that started may go on past the end of the window, and it may pass the
cost cap by its own budget. With the default values the budgets of three runs add up to at most 12 USD, which is three
sweeps, so the run cap ends a night first and the cost cap counts only when somebody raises `MaxRunsPerNight` or a budget.

`SweepRuns` starts the sweep. After the run it reads the findings file and stores the findings whatever the outcome was,
because the run has paid for them. `TriageRuns` starts the triage when the repository has an untriaged finding of any
source and any night. It saves the answer, and for an accepted answer it calls `FindingFiling`, which writes the verdicts
and the issues to file, see [Intake](intake.md#the-filed-finding). After a refused answer the findings stay untriaged for
the next night. Both kinds of run are described in [Agent run](agent-run.md#sweep-runs).

The job ends `done` only when every run of the night ended as it should. A sweep that ended in anything but `Swept`, a
triage that ended in anything but `Triaged`, a refused answer and a prompt over its limit each make the job `failed`, also
when a limit ends the night after them. The reason names the sweep first. The triage still follows a failed sweep, because
the findings may be there. The one exception is a sweep whose record could not be saved. The night of the repository then
ends, because its findings cannot be stored either and the record of a triage would most likely be lost too.

A repository has one try per night, so a worker that dies during a sweep does not pay for a second one after its restart.
Ticks follow one another and one worker owns the database, so no run is in progress when a tick starts. Every job without
an outcome was interrupted then. `IJobLedger.EndInterruptedAsync` ends them all as `failed`, whatever their night and also
outside the window, and the loop logs one warning for each. Their progress, runs and cost stay. Any exception ends the job as `failed` with the
redacted message, and the loop goes on with the next repository. A stop during a run leaves the job open on purpose. A run
that had ended well by then is still recorded, and a night whose triage had ended well still gets its outcome. An error
during a stop, such as findings that could not be stored, is logged before the loop ends.

The runs of the night do not use the queue slots, so one more sandbox than `Cade:Queue:Concurrency` can be up at a time.

### Repository copier

`RepositoryCopierService` calls `RepositoryCopier.CopyOnceAsync` once per tick, starting with a pass at once, and waits
`Cade:RepositoryCopy:PollSeconds` after each pass. What a pass does is in [Repository copy](repository-copy.md#the-pass).
A failure that ends a pass is logged as `The repository copier loop failed and goes on`, and the loop waits the same
interval. A failure of one repository is handled inside the pass.

### Startup sweep

`StartupSweep.RunAsync` runs before any slot claims a task, so everything it finds belongs to a worker that is gone. It
does four things and returns a `StartupReport` with the four counts.

| Step | What it does |
|---|---|
| Sandboxes | `ISandboxRuntime.RemoveAllAsync` removes every sandbox the runtime created, running or not. `DockerSandboxRuntime` lists the containers whose label is `cade.role=agent`, `cade.role=verifier`, `cade.role=sidecar` or the retired `cade.role=sandbox`, including stopped ones, and force removes each together with its volumes. It touches nothing else, so a container without one of those labels stays |
| Run networks | `ISandboxRuntime.RemoveAllNetworksAsync` runs right after the sandboxes are gone, because Docker deletes a network only when no container is attached. `DockerSandboxRuntime` lists the networks whose label is `cade.role=run-network`, detaches the proxy and deletes each |
| Workspaces | `IWorkspaceStore.Sweep` archives every folder under `<DataRoot>/workspaces` as `<DataRoot>/kept/<folder>.tar` and deletes it |
| Git directories | The same `Sweep` call deletes every directory under `<DataRoot>/gitdirs` except those named by `IOutboxStore.WorkspacesInUseAsync`, which are the workspaces of `push_branch` actions of tasks in `delivering` or `needs_human` |

A git directory in that set may still be read by a push, so it stays. Any other git directory belongs to a task that
runs again from the start, or that is over. The sweep goes on after a failure to archive a folder or delete a git directory. Each one that could
not be archived or deleted is logged as a warning that names it, and the totals are logged in one line. A sandbox that
cannot be removed is different, `RemoveAllAsync` rethrows it and the sweep fails, see [Failure modes](#failure-modes).

The sweep assumes one worker process per host. It removes every sandbox, every run network and every workspace folder on the host, so a
second worker on the same host would lose the sandbox it is running. The reaper, the outbox dispatcher and the merge observer do not
wait for the sweep. None starts a sandbox or reads a git directory outside the keep set. The issue poller does not wait
either and starts no sandbox, and the same holds for the repository copier. The night loop starts one, so it waits, see [Night loop](#night-loop).

### What a stop waits for

A stop of `cade worker` waits for these, in this order.

1. The loops get up to 60 seconds, the `HostOptions.ShutdownTimeout` that `AddWorkerLoops` sets, so the slots can hand
   their tasks back.
2. The host is then disposed. The SDK of OpenTelemetry gives the exporters of spans 5 seconds together. The SDK is there
   with `Cade:Telemetry:OtlpEndpoint` set or `Cade:Spans:RetentionDays` above 0, and the exporter for the table `spans`
   comes first, see [Telemetry](telemetry.md#where-a-span-goes).
3. With `Cade:Telemetry:OtlpEndpoint` set, the export of metrics has 5 seconds of its own.
4. With servers in `Cade:Kafka:BootstrapServers`, the producer of run events flushes for at most 2 seconds, see
   [Run events](run-events.md).

## Configuration

`IntakeOptions` binds the section `Cade:Intake`, which [Intake](intake.md#configuration) describes.

`RepositoryCopyOptions` binds the section `Cade:RepositoryCopy`, which
[Repository copy](repository-copy.md#configuration) describes.

`QueueOptions` binds the section `Cade:Queue`. `AddCadeQueue` validates every value when the host starts.

| Key | Default | Meaning |
|---|---|---|
| `Concurrency` | 2 | The number of slots, so the number of tasks that run at once |
| `LeaseSeconds` | 60 | How long a claim or a renewal holds a task |
| `RenewSeconds` | 20 | How often a keeper renews. It must be below `LeaseSeconds` |
| `ReaperPollSeconds` | 30 | How often the reaper runs |
| `PollSeconds` | 2 | How long an idle slot and the outbox dispatcher wait, and how long the reaper waits after a failure |
| `MergePollSeconds` | 60 | How often the merge observer runs |

Every value must be at least 1, and the message is `Cade:Queue:<Key> must be at least 1.` A renewal interval that is not
below the lease gives `Cade:Queue:RenewSeconds must be below LeaseSeconds.` The lease is short on purpose. Renewal
makes it independent of the run length, so a dead worker is noticed within about 90 seconds, which is the lease plus one reaper interval.

`DeliveryOptions` binds the section `Cade:Delivery`, and `AddCadeQueue` validates it when the host starts.

| Key | Default | Meaning |
|---|---|---|
| `ExternalReviewWindowMinutes` | 15 | How long after a delivery the listed external reviewers may write on the pull request before CADE reads it once. It must be at least 1, and the message is `Cade:Delivery:ExternalReviewWindowMinutes must be at least 1.` |

`NightOptions` binds the section `Cade:Night`, and `AddCadeApplication` validates it when the host starts.

| Key | Default | Meaning |
|---|---|---|
| `WindowStart` | `01:00` | When the window opens, as `HH:mm` in the local time of the worker's process |
| `WindowEnd` | `05:00` | When the window closes. The check before each run refuses the run at or after it |
| `MaxCostUsdPerNight` | 30 | No run starts once the runs started in the night have cost this much, in US dollars. A run without a reported cost counts with its budget |
| `MaxRunsPerNight` | 3 | No run starts once this many runs were started in the night |
| `PollSeconds` | 300 | How often the night loop looks at the clock |

| Check | Message |
|---|---|
| A time that is not `HH:mm` | `Cade:Night:<Key> must be a time written as HH:mm.` |
| Equal times | `Cade:Night:WindowEnd must differ from WindowStart.` |
| `MaxCostUsdPerNight` at or below 0 | `Cade:Night:MaxCostUsdPerNight must be above 0.` |
| `MaxRunsPerNight` below 1 | `Cade:Night:MaxRunsPerNight must be at least 1.` |
| `PollSeconds` below 60 | `Cade:Night:PollSeconds must be at least 60.` |

What a clock change does to the window is in [Configuration](../operations/configuration.md#the-night-window).

## Failure modes

| Situation | What happens |
|---|---|
| The worker is killed with `kill -9` | Its sandbox keeps running and its lease runs out. A reaper, in this or another process, returns the task to `queued`, or to `needs_human` after the last attempt. The next worker start removes the orphan sandbox and archives the leftover workspace. `<DataRoot>/runs/<run id>/` keeps `transcript.jsonl` and `stderr.log` and has no `record.json` and no `runs` row |
| Postgres is not reachable at start | The migration fails before the host starts, so no loop and no sweep runs. `PostgresConnections.OpenAsync` turns the refused connection into a `TransientException`, which is a `CadeException`, so the command prints its message as one line without a stack trace and exits with 3. An Npgsql error that is not transient, such as a wrong password, is not a `CadeException`, so the command prints its message, logs the stack trace through `Log.CommandFailed` and exits with 3 |
| The values of the roles cannot be recorded at start | The write runs before the host starts, so no loop and no sweep runs. The command prints the message and exits with 3, as for a failed migration |
| Docker is not reachable at start, or a sandbox or a run network cannot be removed | The sweep throws and `QueueWorkerService` records the exception in `WorkerFailure`, which ends the wait of `WorkerCommand`. No slot has claimed anything. The command rethrows the exception and prints its message as one line. It exits with 3, and it also logs the exception through `Log.CommandFailed` when it is not a `CadeException`. A cancel that is not a stop, such as a timeout of the Docker client, fails the worker the same way. Ctrl+C or SIGTERM during the sweep is not a failure, and the command exits with 0 |
| A worker pauses past its lease and another worker takes the task | The next renewal throws `LeaseLostException`, the keeper cancels its token and sets `Lost`, and the pipeline writes nothing more |
| A task is stopped while its attempt runs | The next renewal finds the lease lost, the keeper cancels its token and the run ends as `Cancelled` with its sandbox removed. The task stays in `needs_human` with `stopped by the owner` |
| A renewal fails for a reason other than a lost lease | A warning is logged and the next tick retries. If the database stays away past the lease, the task is reaped and the next renewal finds the lease lost |
| The host stops while a task runs | The attempt is cancelled and the task returns to `queued`, unless the run had settled an outcome. The stop raises `max_attempt` by one, so it spends no attempt, however many stops a task meets. A crash or `kill -9` leaves the lease to expire, and the reaper counts that as an attempt. The host waits up to 60 seconds |
| An attempt throws out of the pipeline | The error is logged with its stack and the slot waits `PollSeconds` before it claims again |
| The reaper or the outbox dispatcher throws | The error is logged and the loop goes on after `PollSeconds` |
| GitHub cannot be reached, or refuses a read, for one pull request | The merge observer logs a warning for that delivery, records the others and tries the failed one at the next pass |
| The external review of one pull request cannot be read or recorded | The merge observer logs a warning for that pull request, goes on with the next window and reads the failed one again at the next pass, because no row was written for it |
| The epic step throws an `EnvironmentException`, for example because the stored split of one epic cannot be read | The merge observer logs a warning, writes no further action for any epic in this pass, and goes on with the review windows and the blocked tasks. Every pass tries the epics again, and a split that cannot be read fails the step until an operator has repaired its row |
| The merge observer throws outside a delivery and a review window, and it is no `EnvironmentException` of the epic step | The pass ends, the error is logged with its stack and the loop goes on after `MergePollSeconds` |
| The intake pass throws, or one repository fails | The loop logs a failed pass and goes on after `PollSeconds` of `Cade:Intake`. A failed repository is logged and the pass goes on with the next one, see [Intake](intake.md#failure-modes) |
| The repository copy pass throws, or one repository fails | The loop logs a failed pass and goes on after `PollSeconds` of `Cade:RepositoryCopy`. A failed repository is stored and logged and the pass goes on with the next one, see [Repository copy](repository-copy.md#failure-modes) |
| A run of the night fails, or its answer is refused | The job ends `failed` with the run kind and its outcome or the first problem as the reason. The findings of a failed sweep are stored and judged in the same night |
| The night reaches a cap or the end of its window | The job ends `cap_reached` or `window_ended`, and its reason names the run that did not start. The progress stays, and the findings that were stored wait for the next night |
| The night of one repository throws, for example because GitHub cannot list its issues | The error is logged with the secrets redacted, the job ends `failed` with the message, and the next repository has its night |
| The worker stops or dies during a night | The job stays without an outcome until the next tick of a worker, which ends it as `failed`, whenever that is. The repository is not swept again before the next night, and the run that was up counts toward the caps with its budget |
| The outcome of a job cannot be written | The error is logged and the next repository has its night. The next tick finds the job without an outcome and ends it as interrupted |
| The values of a role cannot be read for a run of a night | The run does not start, nothing is added to the job and the job ends `failed` with the message |
| The start of a run cannot be written to the job | The run does not start and the job ends `failed` |
| The cost of a run cannot be written to the job | A warning names the run kind and the job, with the secrets redacted. The budget stays on the job and counts toward the cost cap. The findings or the verdicts of the run are stored as usual |

## Tests

`LeaseKeeperTests`, `StartupSweepTests`, `MergeObserverTests`, `WorkerHostTests` and `QueueCommandLineTests` need `cade-postgres` and carry the Postgres trait. The
others need nothing. [Testing](testing.md) says how to run them.

| Test | What it proves |
|---|---|
| `Keeper_keeps_the_lease_alive` | with a lease of 2 seconds and a renewal every 200 milliseconds, the lease is still valid after 3 seconds and the token is not cancelled |
| `Keeper_cancels_its_token_when_the_lease_is_taken` | after another claim raised the attempt, the token is cancelled within 2 seconds and `Lost` is true |
| `Stopping_cancels_the_token_without_marking_the_lease_lost` | cancelling the stop token cancels the keeper token and `Lost` stays false |
| `Keeper_renews_after_stopping_until_it_is_disposed` | after the stop token is cancelled the lease still moves forward, and it stops moving once the keeper is disposed |
| `Startup_sweep_removes_orphan_sandboxes` | the count of `RemoveAllAsync` is the count in the report, and the networks are removed after the sandboxes |
| `Startup_sweep_removes_leftover_run_networks` | the count of `RemoveAllNetworksAsync` is `NetworksRemoved` in the report |
| `Startup_sweep_archives_leftover_workspaces` | a leftover folder becomes `kept/r1.tar` and the folder is gone |
| `Git_directory_of_a_task_waiting_for_delivery_is_kept` | the git directory named by a pending push of a delivering task stays and an unnamed one is removed |
| `QueueOptionsTests` | the defaults pass, a renewal interval that is not below the lease fails, and each value below 1 fails with its own message |
| `Loops_are_registered_with_a_sixty_second_shutdown_timeout` | `AddWorkerLoops` registers the four services in order, when no repository is configured, and sets the shutdown timeout |
| `Intake_and_night_loops_follow_the_four_loops_when_a_repository_is_configured` | with one entry under `Cade:Intake:Repositories`, `AddWorkerLoops` adds `IssuePollerService` and `NightLoopService` after the four services |
| `The_copier_loop_needs_a_repository_and_a_poll_time` | `AddWorkerLoops` adds `RepositoryCopierService` as the last loop with a repository and a `PollSeconds` of 60, and not with 0 or without a repository |
| `Worker_loops_are_registered_only_for_the_worker_command` | `AddCommand` registers the four services for `worker` and none for `enqueue` and `retry` |
| `Intake_and_night_loops_are_registered_only_with_repositories` | `AddCommand` registers `IssuePollerService` and `NightLoopService` for `worker` only when a repository is configured |
| `Failure_waits_before_the_next_tick` | a `PollingService` whose tick throws logs `The test loop failed and goes on`, asks `WaitAfter` with `failed` true, gets the wait of an hour it was built with and ticks no second time within 200 milliseconds. A stop during that wait ends `ExecuteAsync` without an error |
| `Reaper_waits_less_after_a_failure` | with `ReaperPollSeconds` at an hour and `PollSeconds` at 0, a reap that throws is logged as `The reaper loop failed and goes on` and the next reap follows at once. After that good reap no third reap comes within 200 milliseconds |
| `Dispatcher_drains_before_waiting` | with `PollSeconds` at an hour, one tick dispatches three due actions and claims once more to find the outbox empty, and no fifth claim comes within 200 milliseconds |
| `Worker_migrates_a_fresh_database_before_its_loops_start` | the command `worker` on an empty database applies every migration, logs the startup sweep, stops when the test asks it to and exits with 0 |
| `Worker_records_the_values_of_its_file_before_its_loops_start` | the command `worker` on an empty database writes five rows of `role_defaults`, the reviewer's with the turns it was given, and no row of `role_settings` |
| `Failed_startup_sweep_prints_one_line_and_exits_3` | a sweep that throws `InvalidInputException` prints its message as the only stderr line and exits with 3 |
| `Cancelled_call_that_is_not_a_stop_fails_the_worker` | a `TaskCanceledException` from the sweep exits with 3 and does not read as a stop |
| `Worker_delivers_an_enqueued_task` | with real loops over a scripted sandbox, the task is delivered. The remote has one commit on `agent/<id>` by the configured author, one draft pull request exists, all five actions are done, the git directory is gone and the run row is `committed`. The test waits up to 30 seconds |
| `Worker_stores_the_spans_of_a_task` | with one kept day, the `spans` table gets the trace of the delivered task, with its `attempt`, `stage running`, `run implement`, step and `delivery open_pull_request` spans |
| `A_worker_with_the_store_off_writes_no_span` | without the export, a delivered task leaves `spans` empty |
| `Stopping_the_worker_returns_a_running_task_to_queued` | stopping the host during a hanging run leaves the task `queued` on attempt 1 and removes every sandbox it started |
| `A_stopped_task_ends_its_run_and_stays_stopped` | with a lease of 6 seconds and a renewal every 2, a stop of a task with a hanging run ends the run as `cancelled` and removes its sandbox within 15 seconds, and the task keeps `needs_human`, the reason of the stop and its `state_since` |
| `Reaper_requeues_a_task_whose_worker_died` | a task claimed by `dead-worker` with an expired lease is reaped, run again and delivered on attempt 2 |
| `Two_slots_deliver_two_tasks_of_one_repository` | with two slots, two tasks of one repository are both delivered and the remote has both branches |
| `Observer_records_every_finished_pull_request` | with two merged or closed pull requests and one open one, the pass returns 2 and the open one stays `open` |
| `Failure_for_one_delivery_does_not_stop_the_others` | a failing read for one delivery leaves it `open`, records the other, and logs a warning that names the task and shows the token as `***` |
| `Unreachable_pull_request_logs_the_cade_message_and_is_observed_again` | with the real GitHub adapter on a `StubGitHubServer` that answers 404, the pass records nothing, the task stays `open` and the warning holds `GitHub answered 404 for test/sample#1, which does not exist or is gone.` and not `Not Found`. After the stub answers the pull request as merged, the next pass records it |
| `Delivered_pull_request_gets_the_awaiting_label_back` | an open pull request of a `delivered` task without the label gets one `add_labels` with the key `restore-pr-<epoch>`, and a second pass adds none |
| `Delivered_pull_request_with_the_label_gets_no_action` | a delivered task whose pull request carries the label gets no action |
| `Pull_request_of_a_task_that_does_not_wait_loses_the_label` | a `queued` task whose open pull request carries the label gets one `remove_labels` with the key `clear-pr-<epoch>` |
| `Pull_request_of_a_task_in_a_leased_state_or_delivering_is_left_alone` | the five leased states and `delivering` get no action |
| `Restore_follows_a_new_waiting_period` | a new `state_since` gives a second restore |
| `Unlisted_or_late_review_text_starts_no_round` | a comment, a review with changes requested and a review comment on a pull request delivered 20 minutes ago, with a window of 15 minutes. Written inside the window by an account the policy does not list, or by a listed account after the window, they give a round that did not start and holds no text, the task stays `delivered` and no action is written |
| `A_typed_fix_holds_the_window` | a `/fix` of the owner on the pull request of a delivered issue task whose window ended gives no round and one line that a `/fix` waits |
| `A_fix_of_the_panel_holds_the_window` | the same `/fix` with the marker of a `post_command` key of the task and its attempt does the same |
| `A_command_that_is_not_posted_yet_holds_the_window` | without a comment, a `pending` `post_command` of the attempt gives no round, and once the action is `failed` the next pass records it |
| `A_fix_written_after_the_comments_were_listed_holds_the_window` | a fix of the page that is written while the comments are listed, `pending` for a round that would start and `done` for one that would only be recorded, leaves no `review_rounds` row and the task `delivered`, with the line that a `/fix` waits |
| `A_round_waits_for_a_fix_that_is_being_written` | a record that meets an open transaction which holds the row of the task and writes a fix waits for it and answers `FixWaits` |

`WorkerHostTests` builds a host on the services of `PipelineFixture` and adds `AddCadeQueue`, `AddWorkerLoops` and
`AddMirrorLock` through its configure hook, with a configuration that lists no intake repository. No test calls `RemoveAllAsync` of `DockerSandboxRuntime`, because it would
remove the sandboxes of tests that run in parallel. The tests use `SpyRuntime` and `ScriptedSandboxRuntime`.

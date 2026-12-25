using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using Cade.Worker.Hosting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Worker;

public sealed class PollingServiceTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(200);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Failure_waits_before_the_next_tick()
    {
        var logger = new CapturingLogger<PollingServiceTests>();
        using var loop = new FailingLoop(TimeSpan.FromHours(1), logger);

        await RunUntilQuietAsync(loop, loop.Waiting);

        Assert.Equal(1, loop.Ticks);
        Assert.Equal((true, TimeSpan.FromHours(1)), Assert.Single(loop.Waits));
        Assert.Equal("The test loop failed and goes on", Assert.Single(logger.Entries).Message);
        Assert.True(loop.ExecuteTask?.IsCompletedSuccessfully);
    }

    /// <summary>
    /// A second reap within the deadline shows that a failure does not wait <see cref="QueueOptions.ReaperPollSeconds"/>.
    /// A third one before the stop would mean that a good reap did not wait that long.
    /// </summary>
    [Fact]
    public async Task Reaper_waits_less_after_a_failure()
    {
        var queue = new FailingOnceQueue();
        var logger = new CapturingLogger<ReaperService>();
        var options = Options.Create(new QueueOptions { ReaperPollSeconds = 3600, PollSeconds = 0 });
        using var service = new ReaperService(new Reaper(queue, NullLogger<Reaper>.Instance), options, logger);

        await RunUntilQuietAsync(service, queue.ReapedAgain);

        Assert.Equal(2, queue.Reaps);
        Assert.Equal("The reaper loop failed and goes on", Assert.Single(logger.Entries).Message);
    }

    /// <summary>
    /// <see cref="QueueOptions.PollSeconds"/> is an hour.
    /// The three due actions and the empty claim after them therefore all fall in the first tick.
    /// A fifth claim before the stop would mean that the tick did not wait once the outbox was empty.
    /// </summary>
    [Fact]
    public async Task Dispatcher_drains_before_waiting()
    {
        var store = new DueActions(3);
        var dispatcher = new OutboxDispatcher(
            store, [], new NoSecrets(), new NoWorkspaces(), NullLogger<OutboxDispatcher>.Instance);
        var options = Options.Create(new QueueOptions { PollSeconds = 3600 });
        using var service = new OutboxDispatcherService(dispatcher, options, NullLogger<OutboxDispatcherService>.Instance);

        await RunUntilQuietAsync(service, store.Drained);

        Assert.Equal(4, store.Claims);
    }

    /// <summary>The quiet time after the signal lets a loop that does not wait tick again before the stop.</summary>
    private static async Task RunUntilQuietAsync(BackgroundService service, Task signal)
    {
        await service.StartAsync(Ct);
        await signal.WaitAsync(Deadline, Ct);
        await Task.Delay(Quiet, Ct);
        await service.StopAsync(Ct);
    }

    private sealed class FailingLoop(TimeSpan wait, ILogger logger) : PollingService("test", wait, logger)
    {
        private readonly ConcurrentQueue<(bool Failed, TimeSpan Wait)> _waits = new();
        private readonly TaskCompletionSource _waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _ticks;

        public int Ticks => Volatile.Read(ref _ticks);

        public IReadOnlyList<(bool Failed, TimeSpan Wait)> Waits => [.. _waits];

        public Task Waiting => _waiting.Task;

        protected override Task TickAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref _ticks);
            return Task.FromException(new InvalidOperationException("The tick failed."));
        }

        protected override TimeSpan WaitAfter(bool failed)
        {
            var given = base.WaitAfter(failed);
            _waits.Enqueue((failed, given));
            _waiting.TrySetResult();
            return given;
        }
    }

    private sealed class FailingOnceQueue : ITaskQueue
    {
        private readonly TaskCompletionSource _reapedAgain = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _reaps;

        public int Reaps => Volatile.Read(ref _reaps);

        public Task ReapedAgain => _reapedAgain.Task;

        public Task<IReadOnlyList<ReapedTask>> ReapAsync(CancellationToken ct)
        {
            if (Interlocked.Increment(ref _reaps) == 1)
            {
                return Task.FromException<IReadOnlyList<ReapedTask>>(new InvalidOperationException("The database is gone."));
            }

            _reapedAgain.TrySetResult();
            return Task.FromResult<IReadOnlyList<ReapedTask>>([]);
        }

        public Task<Claim?> ClaimAsync(string holder, TimeSpan duration, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task RenewAsync(Lease lease, TimeSpan duration, CancellationToken ct) => throw new NotSupportedException();

        public Task TransitionAsync(
            Lease lease, TaskState from, TaskState to, string? reason, IReadOnlyList<NewOutboxAction> actions,
            CancellationToken ct) =>
            throw new NotSupportedException();

        public Task DeliverAsync(
            Lease lease, MergeProposal? proposal, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task ProposeSplitAsync(
            Lease lease, SplitDecision split, string reason, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<EnqueueResult> EnqueueAsync(NewTask task, CancellationToken ct) => throw new NotSupportedException();

        public Task<TaskState> RequeueAsync(
            Lease lease, TaskState from, string reason, TimeSpan delay, bool spendsAttempt, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<TransitionResult> RetryAsync(TaskId task, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class DueActions(int count) : IOutboxStore
    {
        private readonly TaskCompletionSource _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _claims;

        public int Claims => Volatile.Read(ref _claims);

        public Task Drained => _drained.Task;

        public Task<IOutboxClaim?> ClaimNextAsync(CancellationToken ct)
        {
            var claim = Interlocked.Increment(ref _claims);
            if (claim <= count)
            {
                return Task.FromResult<IOutboxClaim?>(new UnhandledClaim(claim));
            }

            _drained.TrySetResult();
            return Task.FromResult<IOutboxClaim?>(null);
        }

        public Task<IReadOnlyDictionary<string, OutboxResult>> ResultsOfAsync(
            IReadOnlyList<string> keys, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<WorkspaceLocation>> WorkspacesInUseAsync(CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<int> EnqueueForIssueAsync(
            IssueKey issue, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<OutboxWriteResult> EnqueueForTaskAsync(
            TaskKey task, int attempt, TaskState expected, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    /// <summary>No handler takes its action, so the dispatcher fails it without reading the secrets or a workspace.</summary>
    private sealed class UnhandledClaim(int id) : IOutboxClaim
    {
        public OutboxAction Action { get; } = new(
            Id: id,
            TaskKey: null,
            Attempt: null,
            Seq: id,
            Type: OutboxActionType.PostComment,
            IdempotencyKey: "unhandled",
            Payload: new object(),
            Tries: 0,
            MaxTries: 5,
            IssueKey: null,
            FindingKey: null);

        public Task<IReadOnlyList<PushBranchPayload>> CompleteAsync(OutboxResult result, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task FailAsync(string error, TimeSpan? retryAfter, CancellationToken ct) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class NoSecrets : ISecretStore
    {
        public SecretSet Read() => throw new NotSupportedException();

        public bool TryRead([NotNullWhen(true)] out SecretSet? loaded, [NotNullWhen(false)] out string? failure) =>
            throw new NotSupportedException();
    }

    private sealed class NoWorkspaces : IWorkspaceStore
    {
        public Task<Workspace> CreateAsync(WorkspaceRequest request, CancellationToken ct) => throw new NotSupportedException();

        public Task<Workspace> CheckOutAsync(Workspace source, CommitId commit, RunId run, CancellationToken ct) =>
            throw new NotSupportedException();

        public ArchiveResult Archive(Workspace workspace) => throw new NotSupportedException();

        public void DeleteWorkspace(Workspace workspace) => throw new NotSupportedException();

        public void DeleteGitDirectory(Workspace workspace) => throw new NotSupportedException();

        public SweepReport Sweep(IReadOnlyCollection<WorkspaceLocation> keep) => throw new NotSupportedException();
    }
}

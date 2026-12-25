using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Cade.Application.Runs.Events;
using Cade.Domain.Runs;

namespace Cade.Application.Panel;

/// <summary>Every member is safe to call from several threads.</summary>
public sealed class RunEventLog
{
    public const int MaxRuns = 100;
    public const int FollowerBacklog = 256;

    private readonly Lock _lock = new();
    private readonly Dictionary<RunId, SortedList<int, RunEvent>> _runs = [];

    /// <summary>
    /// Apart from the runs, so that a follower of a run the log does not hold still gets the events that come later.
    /// </summary>
    private readonly Dictionary<RunId, List<Channel<RunEvent>>> _followers = [];

    /// <summary>
    /// Ignores an event whose run and number the log already holds, so a second read of the topic changes nothing.
    /// The run that leaves above MaxRuns is the oldest by the time of its events and not of their arrival.
    /// A second read brings old runs again.
    /// </summary>
    public void Append(RunEvent runEvent)
    {
        lock (_lock)
        {
            if (!_runs.TryGetValue(runEvent.Run, out var events))
            {
                events = [];
                _runs.Add(runEvent.Run, events);
            }

            if (!events.TryAdd(runEvent.Sequence, runEvent))
            {
                return;
            }

            Offer(runEvent);

            if (_runs.Count > MaxRuns)
            {
                _runs.Remove(_runs.MinBy(run => run.Value.Values[^1].At).Key);
            }
        }
    }

    public IReadOnlyList<RunSummary> Runs()
    {
        lock (_lock)
        {
            return [.. _runs.Select(run => SummaryOf(run.Key, run.Value))];
        }
    }

    public IReadOnlyList<RunEvent> EventsOf(RunId run)
    {
        lock (_lock)
        {
            return CopyOf(run);
        }
    }

    /// <summary>
    /// The events that the log holds, in the order of their numbers, and then each new one as it arrives, until ct is cancelled.
    /// A number that arrives after a higher one comes late, so the reader sorts.
    /// The sequence ends early when the follower falls FollowerBacklog events behind.
    /// One lock covers the copy and the new follower, so no event is missed or doubled between the copy and the first new one.
    /// </summary>
    public async IAsyncEnumerable<RunEvent> FollowAsync(RunId run, [EnumeratorCancellation] CancellationToken ct)
    {
        var follower = Channel.CreateBounded<RunEvent>(FollowerBacklog);
        RunEvent[] held;

        lock (_lock)
        {
            held = CopyOf(run);
            if (!_followers.TryGetValue(run, out var followers))
            {
                followers = [];
                _followers.Add(run, followers);
            }

            followers.Add(follower);
        }

        try
        {
            foreach (var runEvent in held)
            {
                ct.ThrowIfCancellationRequested();
                yield return runEvent;
            }

            await foreach (var runEvent in follower.Reader.ReadAllAsync(ct))
            {
                yield return runEvent;
            }
        }
        finally
        {
            lock (_lock)
            {
                Forget(run, follower);
            }
        }
    }

    /// <summary>A follower with a full buffer is ended here, so that Append never waits.</summary>
    private void Offer(RunEvent runEvent)
    {
        if (!_followers.TryGetValue(runEvent.Run, out var followers))
        {
            return;
        }

        for (var index = followers.Count - 1; index >= 0; index--)
        {
            var follower = followers[index];
            if (!follower.Writer.TryWrite(runEvent))
            {
                follower.Writer.Complete();
                Forget(runEvent.Run, follower);
            }
        }
    }

    private static RunSummary SummaryOf(RunId run, SortedList<int, RunEvent> events)
    {
        var newest = events.Values[^1];
        return new RunSummary(
            Run: run,
            Started: events.GetValueOrDefault(1),
            Newest: newest,
            Held: events.Count,
            HasGaps: events.Keys[0] != 1 || events.Count != newest.Sequence,
            IsFinished: newest.Content is RunEventContent.Finished);
    }

    private RunEvent[] CopyOf(RunId run) => _runs.TryGetValue(run, out var events) ? [.. events.Values] : [];

    private void Forget(RunId run, Channel<RunEvent> follower)
    {
        if (_followers.TryGetValue(run, out var followers) && followers.Remove(follower) && followers.Count == 0)
        {
            _followers.Remove(run);
        }
    }
}

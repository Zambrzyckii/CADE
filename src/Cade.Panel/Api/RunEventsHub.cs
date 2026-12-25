using System.Runtime.CompilerServices;
using Cade.Application.Panel;
using Cade.Application.Runs.Events;
using Cade.Panel.Security;
using Microsoft.AspNetCore.SignalR;

namespace Cade.Panel.Api;

internal sealed class RunEventsHub(RunEventLog events, FailureText failureText, ILogger<RunEventsHub> logger) : Hub
{
    /// <summary>
    /// Gives the events that the log holds and then each new one.
    /// The stream ends when the log cuts the follower off, and the browser then follows again.
    /// </summary>
    public async IAsyncEnumerable<RunEventMessageDto> Follow(string? run, [EnumeratorCancellation] CancellationToken ct)
    {
        if (PanelEndpoints.RunIdOf(run) is not { } id)
        {
            yield break;
        }

        await using var followed = events.FollowAsync(id, ct).GetAsyncEnumerator(ct);
        while (await NextAsync(followed, ct) is { } message)
        {
            yield return message;
        }
    }

    /// <summary>Never throws, because SignalR logs what a stream throws as it is and no hub filter sees it.</summary>
    private async Task<RunEventMessageDto?> NextAsync(IAsyncEnumerator<RunEvent> followed, CancellationToken ct)
    {
        try
        {
            return await followed.MoveNextAsync() ? RunEventMessageDto.For(followed.Current) : null;
        }
        catch (Exception) when (ct.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception exception)
        {
            Log.RunStreamFailed(logger, failureText.Of(exception));
            return null;
        }
    }
}

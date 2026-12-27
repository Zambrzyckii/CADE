using Cade.Domain.Tasks;

namespace Cade.Application.Outbox.Commands;

public static class CommandMarker
{
    public static string ForKey(string key) => $"{OutboxMarker.Prefix} command={key} -->";

    // Null for a comment of CADE. A command of the panel is the owner's text only for the attempt it was sent in.
    public static string? OwnerText(string body, TaskKey task, int attempt)
    {
        var key = OutboxKeys.For(task, attempt, OutboxActionType.PostCommand);
        var start = ForKey($"{key}/").Replace(" -->", "", StringComparison.Ordinal);
        if (body.Contains(start, StringComparison.Ordinal))
        {
            return OutboxMarker.WithoutMarkers(body).TrimEnd();
        }

        return body.Contains(OutboxMarker.Prefix, StringComparison.Ordinal) ? null : body;
    }
}

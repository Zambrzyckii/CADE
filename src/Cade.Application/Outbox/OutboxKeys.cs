using System.Globalization;
using Cade.Domain.Tasks;

namespace Cade.Application.Outbox;

public static class OutboxKeys
{
    public static string For(long taskId, int attempt, OutboxActionType type, string? purpose = null)
    {
        if (purpose is not null && !TaskId.TryParse(purpose, out _))
        {
            throw new ArgumentException($"Purpose '{purpose}' must be lowercase words joined by '-'.", nameof(purpose));
        }

        var key = string.Create(CultureInfo.InvariantCulture, $"task/{taskId}/attempt/{attempt}/{type.KeyName}");
        return purpose is null ? key : $"{key}/{purpose}";
    }

    public static string ForIssue(long issueId, OutboxActionType type, string purpose)
    {
        if (purpose is null || !TaskId.TryParse(purpose, out _))
        {
            throw new ArgumentException($"Purpose '{purpose}' must be lowercase words joined by '-'.", nameof(purpose));
        }

        return string.Create(CultureInfo.InvariantCulture, $"issue/{issueId}/{type.KeyName}/{purpose}");
    }
}

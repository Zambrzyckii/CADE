using System.Globalization;
using Cade.Domain.Findings;
using Cade.Domain.Tasks;

namespace Cade.Application.Outbox;

public static class OutboxKeys
{
    public static string For(TaskKey task, int attempt, OutboxActionType type, OutboxPurpose? purpose = null)
    {
        var key = string.Create(CultureInfo.InvariantCulture, $"task/{task.Value}/attempt/{attempt}/{type.KeyName}");
        return purpose is null ? key : $"{key}/{purpose.Value}";
    }

    public static string ForIssue(IssueKey issue, OutboxActionType type, OutboxPurpose purpose) =>
        string.Create(CultureInfo.InvariantCulture, $"issue/{issue.Value}/{type.KeyName}/{purpose.Value}");

    public static string ForFinding(FindingKey finding, OutboxActionType type, OutboxPurpose purpose) =>
        string.Create(CultureInfo.InvariantCulture, $"finding/{finding.Value}/{type.KeyName}/{purpose.Value}");
}

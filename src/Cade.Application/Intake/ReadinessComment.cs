using System.Security.Cryptography;
using System.Text;
using Cade.Application.Outbox;

namespace Cade.Application.Intake;

public static class ReadinessComment
{
    public const string NoProject =
        "CADE watches this repository but has no project for it, so it cannot start this issue. " +
        "The operator adds the repository to harness/projects.json in CADE.";

    private const int PurposeDigits = 12;

    /// <summary>
    /// A cut does not change the idempotency key, because <see cref="PurposeFor"/> hashes the problems before any cut.
    /// </summary>
    public static string For(IReadOnlyList<string> problems)
    {
        var list = string.Join('\n', problems.Select(problem => $"- {problem}"));
        return CommentBudget.Fit(room => Build(CommentText.Cut(list, room)));
    }

    public static OutboxPurpose PurposeFor(IReadOnlyList<string> problems)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', problems)));
        return OutboxPurpose.For("needs-spec", Convert.ToHexStringLower(hash)[..PurposeDigits]);
    }

    private static string Build(string list) =>
        "CADE did not start this issue, because its task is not ready. These rules are broken.\n\n" +
        CommentText.Fenced(list) +
        $"\n\nCADE checks the issue again on its next pass and removes the label {AgentLabels.NeedsSpec} once the task is ready.";
}

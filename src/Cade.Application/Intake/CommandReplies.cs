namespace Cade.Application.Intake;

public static class CommandReplies
{
    public const string AnswerTaken = "CADE started a new attempt with your answer added to the task.";
    public const string RetryTaken = "CADE started a new attempt.";
    public const string FixTaken = "CADE started a fix round on this pull request.";

    public static string Ignored(string reason) => $"CADE ignored this comment, {reason}";
}

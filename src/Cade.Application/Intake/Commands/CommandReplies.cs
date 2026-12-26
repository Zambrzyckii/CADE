namespace Cade.Application.Intake.Commands;

public static class CommandReplies
{
    public const string AnswerTaken = "CADE started a new attempt with your answer added to the task.";
    public const string RetryTaken = "CADE started a new attempt.";
    public const string FixTaken = "CADE started a fix round on this pull request.";
    public const string ApproveTaken = "CADE closed this epic and is opening its issues.";
    public const string RejectTaken =
        "CADE recorded your reason. It plans this epic again with the reason added, unless this was the second rejection, "
        + "which stops the epic and asks you to write the issues.";

    public static string Ignored(string reason) => $"CADE ignored this comment, {reason}";
}

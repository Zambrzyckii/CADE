namespace Cade.Application.Intake;

public static class QuestionComment
{
    private const string Opening = "The agent stopped to ask a question before it finished the task.";

    private const string Closing =
        "Reply in a comment on this issue. Your reply starts a new attempt with the question and your answer added to the task.";

    public static string For(string question) => CommentBudget.Fit(room => Build(CommentText.Cut(question, room)));

    /// <summary>Stands in when the check refuses the comment with the question. reason must never hold the question.</summary>
    public static string Withheld(string reason) => $"{Opening}\n\nThe question could not be shown, {reason}.\n\n{Closing}";

    private static string Build(string question) => $"{Opening}\n\n{CommentText.Fenced(question)}\n\n{Closing}";
}

namespace Cade.Application.Outbox.Items;

public static class ItemRefusals
{
    public const string WaitedTooLong = "It waited longer than ten minutes for the worker, so CADE no longer carries it out.";
    public const string Gone = "GitHub no longer has this item.";
    public const string NotOpen = "It is no longer open.";
    public const string NoLongerOpen = "The pull request is no longer open.";
    public const string AlreadyMerged = "The pull request was merged.";
    public const string NotAPullRequest = "It is no pull request.";
    public const string NotAnIssue = "It is no issue.";
    public const string OtherAccount = "Another account opened it.";
    public const string Draft = "The pull request is a draft.";
    public const string HeadMoved = "The pull request has new commits since the page showed it.";
    public const string BaseChanged = "The base branch of the pull request changed since the page showed it.";
    public const string CadeWorks = "CADE still works on the task of this pull request.";
    public const string ChecksNotRead = "CADE could not read the checks of this commit.";
    public const string ChecksFailed = "A check of this commit failed.";
    public const string ChecksRunning = "The checks of this commit still run.";
    public const string GitHubRefused = "GitHub did not merge it.";

    public static string UnknownLabel(string name) => $"The repository has no label '{name}'.";
}

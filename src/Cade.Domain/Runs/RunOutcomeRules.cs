namespace Cade.Domain.Runs;

public static class RunOutcomeRules
{
    extension(RunOutcome outcome)
    {
        public bool IsSuccess => outcome is RunOutcome.PullRequestOpened or RunOutcome.NoChanges;

        public bool KeepsWorkspace => !outcome.IsSuccess;
    }
}

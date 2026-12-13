namespace Cade.Domain.Runs;

public static class RunOutcomeRules
{
    extension(RunOutcome outcome)
    {
        public bool IsSuccess => outcome is RunOutcome.Committed or RunOutcome.NoChanges;

        public bool KeepsWorkspace => !outcome.IsSuccess;

        public bool KeepsGitDirectory => outcome is RunOutcome.Committed;
    }
}

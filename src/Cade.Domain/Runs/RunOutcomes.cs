namespace Cade.Domain.Runs;

public static class RunOutcomes
{
    extension(RunOutcome outcome)
    {
        public bool IsSuccess =>
            outcome is RunOutcome.Committed or RunOutcome.NoChanges or RunOutcome.Reviewed or RunOutcome.Planned;

        public bool ArchivesWorkspace => !outcome.IsSuccess;

        public bool KeepsGitDirectory => outcome is RunOutcome.Committed;
    }
}

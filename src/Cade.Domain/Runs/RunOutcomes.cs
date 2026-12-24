namespace Cade.Domain.Runs;

public static class RunOutcomes
{
    extension(RunOutcome outcome)
    {
        public bool IsSuccess =>
            outcome is RunOutcome.Committed or RunOutcome.NoChanges or RunOutcome.Reviewed or RunOutcome.Planned
                or RunOutcome.Swept or RunOutcome.Triaged;

        public bool WentWrong => !outcome.IsSuccess && outcome is not RunOutcome.Cancelled;

        public bool ArchivesWorkspace => !outcome.IsSuccess;

        public bool KeepsGitDirectory => outcome is RunOutcome.Committed;
    }
}

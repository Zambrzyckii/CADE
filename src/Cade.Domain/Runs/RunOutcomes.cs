namespace Cade.Domain.Runs;

public static class RunOutcomes
{
    extension(RunOutcome outcome)
    {
        public bool IsSuccess => outcome switch
        {
            RunOutcome.Committed => true,
            RunOutcome.NoChanges => true,
            RunOutcome.Reviewed => true,
            RunOutcome.Planned => true,
            RunOutcome.Swept => true,
            RunOutcome.Triaged => true,
            _ => false,
        };

        public bool WentWrong => !outcome.IsSuccess && outcome is not RunOutcome.Cancelled;

        public bool ArchivesWorkspace => !outcome.IsSuccess;

        public bool KeepsGitDirectory => outcome is RunOutcome.Committed;
    }
}

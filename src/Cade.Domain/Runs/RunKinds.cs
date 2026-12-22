namespace Cade.Domain.Runs;

public static class RunKinds
{
    extension(RunKind kind)
    {
        public bool IsOwnedByJob => kind is RunKind.Sweep or RunKind.Triage;
    }
}

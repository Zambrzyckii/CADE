namespace Cade.Application.RepositoryCopy;

public static class CopyIntervals
{
    public static readonly TimeSpan FullEvery = TimeSpan.FromHours(1);
    public static readonly TimeSpan Overlap = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan ClosedFor = TimeSpan.FromDays(30);
    public static readonly TimeSpan ChecksEvery = TimeSpan.FromMinutes(10);
}

namespace Cade.Application.RepositoryCopy;

public sealed class RepositoryCopyOptions
{
    public const string SectionName = "Cade:RepositoryCopy";

    // 0 hosts no copier.
    public int PollSeconds { get; set; }
}

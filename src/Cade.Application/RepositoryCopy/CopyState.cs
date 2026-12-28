namespace Cade.Application.RepositoryCopy;

public sealed record CopyState(DateTimeOffset? ReadAt, DateTimeOffset? FullReadAt);

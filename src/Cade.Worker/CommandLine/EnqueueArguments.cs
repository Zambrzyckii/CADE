namespace Cade.Worker.CommandLine;

internal sealed record EnqueueArguments(string TaskPath, string Repository, string BaseBranch, int Priority) : CommandArguments;

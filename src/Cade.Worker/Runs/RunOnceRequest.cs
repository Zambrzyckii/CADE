namespace Cade.Worker.Runs;

internal sealed record RunOnceRequest(string Repo, string TaskFilePath, string BaseBranch);

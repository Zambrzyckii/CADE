namespace Apss.Worker.Runs;

public sealed record RunOnceRequest(string Repo, string TaskFilePath, string BaseBranch);

namespace Apss.Worker.Git;

public sealed record Workspace(string Path, string Branch, string BaseCommit, string RunId, string TaskId);

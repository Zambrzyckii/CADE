namespace Apss.Worker.Delivery;

public static class AgentRefs
{
    public const string Prefix = "agent/";

    public static string ForTask(string taskId) => Prefix + taskId;

    public static void EnsureAgentRef(string branch)
    {
        if (!branch.StartsWith(Prefix, StringComparison.Ordinal) || branch.Length == Prefix.Length)
        {
            throw new InvalidOperationException($"Branch '{branch}' is not under '{Prefix}'.");
        }
    }
}

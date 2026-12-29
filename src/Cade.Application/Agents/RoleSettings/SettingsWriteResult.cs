namespace Cade.Application.Agents.RoleSettings;

public abstract record SettingsWriteResult
{
    public sealed record Written(int Count) : SettingsWriteResult;

    public sealed record Outdated(AgentRole Role) : SettingsWriteResult;
}

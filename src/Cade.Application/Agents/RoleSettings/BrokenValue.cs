namespace Cade.Application.Agents.RoleSettings;

// Key is the name of the member of AgentProfileOptions. Rule is a clause such as "must be above 0".
public sealed record BrokenValue(string Key, string Rule);

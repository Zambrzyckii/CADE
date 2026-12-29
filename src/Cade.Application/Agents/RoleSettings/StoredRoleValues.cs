namespace Cade.Application.Agents.RoleSettings;

public sealed record StoredRoleValues(long Id, AgentRole Role, RoleValues Values, DateTimeOffset ChangedAt);

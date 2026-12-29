namespace Cade.Application.Agents.RoleSettings;

// Basis is the id of the newest row that the sender read, or null when the role had none.
public sealed record NewRoleValues(AgentRole Role, long? Basis, RoleValues Values);

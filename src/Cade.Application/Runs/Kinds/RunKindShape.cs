using Cade.Application.Agents;

namespace Cade.Application.Runs.Kinds;

/// <summary>
/// Sidecars is whether the sidecars of the project start, which serve the checks of a checkout.
/// Answer is the structured answer the agent must return, or null when it returns none.
/// </summary>
public sealed record RunKindShape(bool Workspace, bool Sidecars, AnswerKind? Answer, SkillNeed Skill);

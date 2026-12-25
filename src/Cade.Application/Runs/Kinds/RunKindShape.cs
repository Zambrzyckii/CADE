using Cade.Application.Agents;

namespace Cade.Application.Runs.Kinds;

/// <summary>
/// Workspace is whether the sandbox mounts the workspace of the run.
/// Sidecars is whether the sidecars of the project start, which serve the checks of a checkout.
/// Answer is the structured answer the agent must return, or null when it returns none.
/// Skill says whether the project must have the skill file of the kind.
/// </summary>
public sealed record RunKindShape(bool Workspace, bool Sidecars, AnswerKind? Answer, SkillNeed Skill);

using Cade.Application.Agents;

namespace Cade.Application.Runs.Kinds;

// What the sandbox of a run kind holds and what its agent returns. Workspace is whether the sandbox mounts the workspace
// of the run, Sidecars whether the sidecars of the project start, which serve the checks of a checkout. Answer is the
// structured answer the agent must return, or null. Skill says whether the project must have <kind>-skill.md.
public sealed record RunKindShape(bool Workspace, bool Sidecars, AnswerKind? Answer, SkillNeed Skill);

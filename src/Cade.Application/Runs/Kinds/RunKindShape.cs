using Cade.Application.Agents;

namespace Cade.Application.Runs.Kinds;

public sealed record RunKindShape(bool Workspace, bool Sidecars, AnswerKind? Answer, SkillNeed Skill);

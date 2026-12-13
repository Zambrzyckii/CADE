using Cade.Application.Runs.Steps;
using Cade.Domain.Runs;

namespace Cade.Application.Runs;

public sealed record RunStepList(RunKind Kind, IReadOnlyList<IRunStep> Steps);

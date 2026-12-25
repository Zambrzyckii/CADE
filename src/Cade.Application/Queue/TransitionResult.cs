using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Queue;

public abstract record TransitionResult
{
    public sealed record Applied(TaskState From, TaskState To) : TransitionResult;

    public sealed record AlreadyThere(TaskState Current) : TransitionResult;

    public sealed record NotApplicable(TaskState Current) : TransitionResult;

    public sealed record Missing : TransitionResult;
}

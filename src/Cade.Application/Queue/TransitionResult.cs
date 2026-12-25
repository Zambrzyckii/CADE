using Cade.Domain.Tasks;

namespace Cade.Application.Queue;

public abstract record TransitionResult
{
    public sealed record Applied(TaskState From, TaskState To) : TransitionResult;

    /// <summary>
    /// The call took effect earlier, because the comment of the command was applied before or the task is already closed.
    /// </summary>
    public sealed record AlreadyThere(TaskState Current) : TransitionResult;

    public sealed record NotApplicable(TaskState Current) : TransitionResult;

    public sealed record Missing : TransitionResult;
}

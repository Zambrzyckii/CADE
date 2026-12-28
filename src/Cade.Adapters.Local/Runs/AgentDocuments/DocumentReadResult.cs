using Cade.Domain.Runs.AgentDocuments;

namespace Cade.Adapters.Local.Runs.AgentDocuments;

internal abstract record DocumentReadResult
{
    public sealed record Missing : DocumentReadResult;

    public sealed record Refused(AgentDocumentOutcome Reason) : DocumentReadResult;

    public sealed record Accepted(string Text, IReadOnlyList<AcceptedPicture> Pictures) : DocumentReadResult;
}

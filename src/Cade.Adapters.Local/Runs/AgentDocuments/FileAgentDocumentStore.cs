using Cade.Application.Panel.AgentDocuments;
using Cade.Application.Ports.Runs;
using Cade.Domain.Runs;
using Cade.Domain.Runs.AgentDocuments;
using Microsoft.Extensions.Logging;

namespace Cade.Adapters.Local.Runs.AgentDocuments;

internal sealed class FileAgentDocumentStore(RunDirectoryLayout layout, ILogger<FileAgentDocumentStore> logger)
    : IAgentDocumentStore
{
    public AgentDocumentOutcome? Keep(RunId run, Func<string, string> redact)
    {
        var read = new DocumentReader(layout.HandoffDirectory(run), redact).Read();

        return read switch
        {
            DocumentReadResult.Missing => null,
            DocumentReadResult.Refused refused => Refuse(run, refused.Reason),
            DocumentReadResult.Accepted accepted => Copy(run, accepted),
            _ => throw new InvalidOperationException($"Unknown document read result {read.GetType().Name}."),
        };
    }

    public AgentDocumentCopy? FindCopy(string recordPath)
    {
        var copy = DocumentCopy.FindBeside(recordPath);
        return copy?.FindText() is { } text ? new AgentDocumentCopy(text, copy.ListPictures()) : null;
    }

    public AgentPicture? FindPicture(string recordPath, PictureName name) =>
        DocumentCopy.FindBeside(recordPath)?.FindPicture(name);

    private AgentDocumentOutcome Refuse(RunId run, AgentDocumentOutcome reason)
    {
        Log.LogDocumentRefused(logger, run.Value, AgentDocumentOutcomeNames.Name(reason));
        return reason;
    }

    private AgentDocumentOutcome Copy(RunId run, DocumentReadResult.Accepted accepted)
    {
        try
        {
            new DocumentCopy(layout.DocumentDirectory(run)).Write(accepted.Text, accepted.Pictures);
            return AgentDocumentOutcome.Kept;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.LogDocumentNotStored(logger, run.Value, exception.Message);
            return AgentDocumentOutcome.NotStored;
        }
    }
}

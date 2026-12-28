using Cade.Domain.Runs.AgentDocuments;

namespace Cade.Application.Panel.AgentDocuments;

public sealed record AgentDocumentCopy(string Text, IReadOnlyList<PictureName> Pictures);

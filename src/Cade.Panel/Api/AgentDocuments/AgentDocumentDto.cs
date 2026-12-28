namespace Cade.Panel.Api.AgentDocuments;

internal sealed record AgentDocumentDto(string Text, IReadOnlyList<string> Pictures);

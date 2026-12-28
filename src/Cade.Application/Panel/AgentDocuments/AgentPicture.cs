using Cade.Domain.Runs.AgentDocuments;

namespace Cade.Application.Panel.AgentDocuments;

public sealed record AgentPicture(ReadOnlyMemory<byte> Content, PictureFormat Format);

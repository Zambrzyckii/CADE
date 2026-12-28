using Cade.Domain.Runs.AgentDocuments;

namespace Cade.Adapters.Local.Runs.AgentDocuments;

internal sealed record AcceptedPicture(PictureName Name, ReadOnlyMemory<byte> Bytes);

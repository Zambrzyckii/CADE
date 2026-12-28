namespace Cade.Adapters.Local.Runs.AgentDocuments;

internal abstract record FileReadResult
{
    public sealed record Missing : FileReadResult;

    public sealed record Linked : FileReadResult;

    public sealed record NotRegular : FileReadResult;

    public sealed record Empty : FileReadResult;

    public sealed record TooLarge : FileReadResult;

    public sealed record Failed(string Error) : FileReadResult;

    public sealed record Content(ReadOnlyMemory<byte> Bytes) : FileReadResult;
}

namespace Cade.Tests.Support.Pipeline;

internal sealed class StoredActionRow
{
    public int Seq { get; set; }

    public string Type { get; set; } = "";

    public string Payload { get; set; } = "";
}

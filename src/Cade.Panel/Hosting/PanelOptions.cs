namespace Cade.Panel.Hosting;

public sealed class PanelOptions
{
    public const string SectionName = "Cade:Panel";

    public int Port { get; set; } = 18080;

    public int NightRunLimitSeconds { get; set; } = 1800;

    /// <summary>Empty means the folder wwwroot next to the executable.</summary>
    public string ClientRoot { get; set; } = "";
}

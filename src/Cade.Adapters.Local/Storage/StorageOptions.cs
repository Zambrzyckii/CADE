namespace Cade.Adapters.Local.Storage;

public sealed class StorageOptions
{
    public const string SectionName = "Cade:Storage";

    public string DataRoot { get; set; } = "";
    public string SecretsFile { get; set; } = "";
    public string PostgresEnvFile { get; set; } = "";
}

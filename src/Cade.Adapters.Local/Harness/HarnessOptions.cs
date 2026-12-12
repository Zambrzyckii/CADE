namespace Cade.Adapters.Local.Harness;

public sealed class HarnessOptions
{
    public string Path { get; set; } = "";

    internal string ResolvePath(string currentDirectory) => System.IO.Path.GetFullPath(Path, currentDirectory);
}

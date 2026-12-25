namespace Cade.Adapters.Local.Runs;

internal sealed record FindingLineDocument(string Text, string? Path = null, string? Evidence = null, string? Category = null);

namespace Cade.Tests.Architecture;

internal sealed record ProjectRule(
    string Project,
    IReadOnlyList<string> Projects,
    IReadOnlyList<string> Packages,
    IReadOnlyList<string> Assemblies);

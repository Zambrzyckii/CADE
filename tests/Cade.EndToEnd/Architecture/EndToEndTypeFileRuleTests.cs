using Cade.Tests.Architecture.Readability;

namespace Cade.EndToEnd.Architecture;

public sealed class EndToEndTypeFileRuleTests : TypeFileRuleTests
{
    protected override IReadOnlyList<string> Projects { get; } = [SourceFiles.EndToEndTests];
}

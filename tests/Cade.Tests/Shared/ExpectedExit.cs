namespace Cade.Tests.Shared;

internal sealed record ExpectedExit(string Text, Func<int, bool> Matches);

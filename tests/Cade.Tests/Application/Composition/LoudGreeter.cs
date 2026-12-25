namespace Cade.Tests.Application.Composition;

internal sealed class LoudGreeter(IGreeter inner, string suffix) : IGreeter
{
    public string Greet() => inner.Greet().ToUpperInvariant() + suffix;
}

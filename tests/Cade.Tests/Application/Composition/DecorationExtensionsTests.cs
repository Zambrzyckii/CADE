using Cade.Application.Composition;
using Microsoft.Extensions.DependencyInjection;

namespace Cade.Tests.Application.Composition;

public sealed class DecorationExtensionsTests
{
    private interface IGreeter
    {
        string Greet();
    }

    private sealed class Greeter : IGreeter
    {
        public string Greet() => "hello";
    }

    private sealed class LoudGreeter(IGreeter inner, string suffix) : IGreeter
    {
        public string Greet() => inner.Greet().ToUpperInvariant() + suffix;
    }

    [Fact]
    public void Decorator_wraps_a_type_registration()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IGreeter, Greeter>();

        services.Decorate<IGreeter>((_, inner) => new LoudGreeter(inner, "!"));

        using var provider = services.BuildServiceProvider();
        Assert.Equal("HELLO!", provider.GetRequiredService<IGreeter>().Greet());
    }

    [Fact]
    public void Decorator_wraps_a_factory_registration()
    {
        var services = new ServiceCollection();
        services.AddSingleton<string>("?");
        services.AddSingleton<IGreeter>(_ => new Greeter());

        services.Decorate<IGreeter>((provider, inner) => new LoudGreeter(inner, provider.GetRequiredService<string>()));

        using var provider = services.BuildServiceProvider();
        Assert.Equal("HELLO?", provider.GetRequiredService<IGreeter>().Greet());
    }

    [Fact]
    public void Missing_registration_throws()
    {
        var services = new ServiceCollection();

        var error = Assert.Throws<InvalidOperationException>(
            () => services.Decorate<IGreeter>((_, inner) => new LoudGreeter(inner, "!")));

        Assert.Contains("must be registered before", error.Message);
    }
}

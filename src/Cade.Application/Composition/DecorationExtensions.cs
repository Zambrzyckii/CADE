using Microsoft.Extensions.DependencyInjection;

namespace Cade.Application.Composition;

public static class DecorationExtensions
{
    // Replaces the last registration of TService with a singleton decorator(provider, inner). inner is built the way the
    // replaced registration said, from its implementation type, its factory or its instance.
    public static IServiceCollection Decorate<TService>(
        this IServiceCollection services, Func<IServiceProvider, TService, TService> decorator) where TService : class
    {
        var index = LastRegistration<TService>(services);
        var inner = InnerFactory<TService>(services[index]);
        services[index] = ServiceDescriptor.Singleton<TService>(provider => decorator(provider, inner(provider)));
        return services;
    }

    private static int LastRegistration<TService>(IServiceCollection services)
    {
        for (var i = services.Count - 1; i >= 0; i--)
        {
            if (services[i].ServiceType == typeof(TService) && !services[i].IsKeyedService)
            {
                return i;
            }
        }

        throw new InvalidOperationException($"{typeof(TService).Name} must be registered before it is decorated.");
    }

    private static Func<IServiceProvider, TService> InnerFactory<TService>(ServiceDescriptor descriptor) where TService : class
    {
        if (descriptor.ImplementationInstance is { } instance)
        {
            return _ => (TService)instance;
        }

        if (descriptor.ImplementationFactory is { } factory)
        {
            return provider => (TService)factory(provider);
        }

        var type = descriptor.ImplementationType
            ?? throw new InvalidOperationException($"{typeof(TService).Name} has a descriptor without an implementation.");
        return provider => (TService)ActivatorUtilities.CreateInstance(provider, type);
    }
}

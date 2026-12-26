using Cade.Domain.Errors;
using Cade.Panel.Hosting;
using Microsoft.AspNetCore.Connections;
using Microsoft.Extensions.Options;

try
{
    await using var app = PanelHost.Build(args);
    PanelHost.CheckStart(app);
    await app.RunAsync();
    return 0;
}
catch (AggregateException aggregate) when (aggregate.InnerExceptions.All(inner => inner is OptionsValidationException))
{
    foreach (var inner in aggregate.InnerExceptions)
    {
        Console.Error.WriteLine(inner.Message);
    }

    return PanelHost.StartFailed;
}
catch (Exception exception) when (exception is CadeException or OptionsValidationException
    || exception is IOException { InnerException: AddressInUseException })
{
    Console.Error.WriteLine(exception.Message);
    return PanelHost.StartFailed;
}

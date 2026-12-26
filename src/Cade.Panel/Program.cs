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
catch (Exception exception) when (IsStartFailure(exception))
{
    Console.Error.WriteLine(exception.Message);
    return PanelHost.StartFailed;
}

static bool IsStartFailure(Exception exception)
{
    var isKnownFailure = exception is CadeException or OptionsValidationException;
    var isTakenAddress = exception is IOException { InnerException: AddressInUseException };

    return isKnownFailure || isTakenAddress;
}

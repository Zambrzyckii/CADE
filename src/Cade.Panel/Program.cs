using Cade.Application.Ports;
using Cade.Domain.Errors;
using Cade.Panel.Hosting;
using Microsoft.AspNetCore.Connections;
using Microsoft.Extensions.Options;

// The code of the worker for a start that failed, see its table of exit codes.
const int StartFailed = 3;

try
{
    await using var app = PanelHost.Build(args);

    // Validated before the start, so that an invalid value of any section ends it with its message alone.
    app.Services.GetService<IStartupValidator>()?.Validate();

    // Builds the data source, so that a missing password file ends the start and not the first request.
    app.Services.GetRequiredService<IPanelQueries>();
    await app.RunAsync();
    return 0;
}
catch (AggregateException aggregate) when (aggregate.InnerExceptions.All(inner => inner is OptionsValidationException))
{
    foreach (var inner in aggregate.InnerExceptions)
    {
        Console.Error.WriteLine(inner.Message);
    }

    return StartFailed;
}
// What the owner can fix is printed as its message alone: a value, a file or a port that is taken.
catch (Exception exception) when (exception is CadeException or OptionsValidationException
    || exception is IOException { InnerException: AddressInUseException })
{
    Console.Error.WriteLine(exception.Message);
    return StartFailed;
}

using Cade.Application.Ports;
using Cade.Domain.Errors;
using Cade.Panel.Hosting;
using Microsoft.Extensions.Options;

try
{
    await using var app = PanelHost.Build(args);

    // Builds the data source, so that a missing password file ends the start and not the first request.
    app.Services.GetRequiredService<IPanelQueries>();
    await app.RunAsync();
    return 0;
}
// What the owner can fix is printed as its message alone, with the exit code of the worker for it.
catch (Exception exception) when (exception is CadeException or OptionsValidationException)
{
    Console.Error.WriteLine(exception.Message);
    return 3;
}

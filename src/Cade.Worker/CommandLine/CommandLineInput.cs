namespace Cade.Worker.CommandLine;

internal sealed record CommandLineInput(RunOnceArguments? Arguments, string? ConfigurationError);

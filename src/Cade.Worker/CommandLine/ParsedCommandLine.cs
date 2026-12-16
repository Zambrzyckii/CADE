namespace Cade.Worker.CommandLine;

internal sealed record ParsedCommandLine(CommandArguments? Arguments, string? ConfigurationError);

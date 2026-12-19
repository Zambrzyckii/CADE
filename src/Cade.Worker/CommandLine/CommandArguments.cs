using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Cade.Worker.CommandLine;

internal abstract record CommandArguments
{
    public const string Usage =
        "usage: cade worker | cade enqueue --repo <owner/name> --task <file> --base <branch> [--priority <n>] "
        + "| cade retry <task>";

    private const string RepoOption = "--repo";
    private const string TaskOption = "--task";
    private const string BaseOption = "--base";
    private const string PriorityOption = "--priority";

    public static bool TryParse(string[] args, [NotNullWhen(true)] out CommandArguments? arguments)
    {
        arguments = (args.Length, args.FirstOrDefault()) switch
        {
            (1, "worker") => new WorkerArguments(),
            (2, "retry") => new RetryArguments(args[1]),
            (_, "enqueue") => ParseEnqueue(args[1..]),
            _ => null,
        };
        return arguments is not null;
    }

    private static EnqueueArguments? ParseEnqueue(string[] options)
    {
        if (options.Length % 2 != 0)
        {
            return null;
        }

        var values = new Dictionary<string, string>();
        for (var i = 0; i < options.Length; i += 2)
        {
            if (options[i] is not (RepoOption or TaskOption or BaseOption or PriorityOption)
                || !values.TryAdd(options[i], options[i + 1]))
            {
                return null;
            }
        }

        var priority = 0;
        if (values.TryGetValue(PriorityOption, out var text)
            && !int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out priority))
        {
            return null;
        }

        return values.TryGetValue(RepoOption, out var repository)
            && values.TryGetValue(TaskOption, out var taskPath)
            && values.TryGetValue(BaseOption, out var baseBranch)
            ? new EnqueueArguments(taskPath, repository, baseBranch, priority)
            : null;
    }
}

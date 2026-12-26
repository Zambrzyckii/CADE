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
            var isKnownOption = options[i] is RepoOption or TaskOption or BaseOption or PriorityOption;
            if (!isKnownOption || !values.TryAdd(options[i], options[i + 1]))
            {
                return null;
            }
        }

        var priority = 0;
        var hasPriority = values.TryGetValue(PriorityOption, out var text);
        if (hasPriority && !int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out priority))
        {
            return null;
        }

        if (!values.TryGetValue(RepoOption, out var repository))
        {
            return null;
        }

        if (!values.TryGetValue(TaskOption, out var taskPath))
        {
            return null;
        }

        if (!values.TryGetValue(BaseOption, out var baseBranch))
        {
            return null;
        }

        return new EnqueueArguments(taskPath, repository, baseBranch, priority);
    }
}

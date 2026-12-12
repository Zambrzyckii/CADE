using System.Diagnostics.CodeAnalysis;

namespace Cade.Worker.CommandLine;

internal sealed record RunOnceArguments(string Repository, string TaskPath, string BaseBranch)
{
    public const string Usage = "usage: cade run-once --repo <owner/name> --task <file> --base <branch>";

    public static bool TryParse(IReadOnlyList<string> args, [NotNullWhen(true)] out RunOnceArguments? arguments)
    {
        arguments = null;
        if (args.Count != 7 || args[0] != "run-once")
        {
            return false;
        }

        var values = new Dictionary<string, string>();
        for (var i = 1; i < args.Count; i += 2)
        {
            if (args[i] is not ("--repo" or "--task" or "--base") || !values.TryAdd(args[i], args[i + 1]))
            {
                return false;
            }
        }

        arguments = new RunOnceArguments(values["--repo"], values["--task"], values["--base"]);
        return true;
    }
}

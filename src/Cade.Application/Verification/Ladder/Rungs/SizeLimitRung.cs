using System.Globalization;
using Cade.Application.Verification.Changes;

namespace Cade.Application.Verification.Ladder.Rungs;

public sealed class SizeLimitRung : ILadderRung
{
    public const string RungName = "Size limit";

    public string Name => RungName;

    public RungResult Evaluate(LadderEvidence evidence)
    {
        var limit = evidence.Project.SizeLimit;
        var counted = evidence.OwnChanges.Files.Where(file => !file.IsCoveredBy(limit.Ignored)).ToArray();
        var tests = counted.Where(file => evidence.Project.TestFiles.Any(glob => glob.Matches(file.Path))).ToArray();
        var production = counted.Except(tests).ToArray();
        var productionLines = Lines(production);
        var testLines = Lines(tests);

        var exceeded = new List<string>();
        AddIfOver(exceeded, production.Length, limit.ProductionFiles, "production files");
        AddIfOver(exceeded, productionLines, limit.ProductionLines, "production lines");
        AddIfOver(exceeded, tests.Length, limit.TestFiles, "test files");
        AddIfOver(exceeded, testLines, limit.TestLines, "test lines");

        if (exceeded.Count == 0)
        {
            return new RungResult(
                Name,
                RungStatus.Passed,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{production.Length} production files and {productionLines} lines, {tests.Length} test files and {testLines} lines"),
                null,
                []);
        }

        var values = ItemList.Format(exceeded);
        return new RungResult(
            Name,
            RungStatus.Failed,
            "over the limit: " + values,
            $"The change is over the size limit of this project, {values}. Make a smaller change that still meets the task. "
            + "If the task cannot be met within the limit, keep the change small and say so in the handoff.",
            []);
    }

    private static int Lines(IEnumerable<FileChange> files) =>
        files.Where(file => !file.IsBinary).Sum(file => file.AddedLines.Count + file.RemovedLines.Count);

    private static void AddIfOver(List<string> exceeded, int value, int limit, string what)
    {
        if (value > limit)
        {
            exceeded.Add(string.Create(CultureInfo.InvariantCulture, $"{value} {what} (limit {limit})"));
        }
    }
}

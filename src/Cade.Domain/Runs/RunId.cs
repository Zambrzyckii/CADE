using System.Globalization;
using Cade.Domain.Tasks;

namespace Cade.Domain.Runs;

public sealed record RunId
{
    private RunId(string value) => Value = value;

    public string Value { get; }

    public static RunId For(TaskId task, DateTimeOffset startedAt) =>
        new($"{task.Value}-{startedAt.UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}");

    public override string ToString() => Value;
}

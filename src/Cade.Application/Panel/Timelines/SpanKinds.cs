namespace Cade.Application.Panel.Timelines;

public static class SpanKinds
{
    private static readonly Dictionary<string, SpanKind> Kinds = new()
    {
        ["attempt"] = SpanKind.Attempt,
        ["stage"] = SpanKind.Stage,
        ["run"] = SpanKind.Run,
        ["step"] = SpanKind.Step,
        ["night"] = SpanKind.Night,
        ["delivery"] = SpanKind.Delivery,
    };

    /// <summary>
    /// Word is what follows the kind in the name, such as running, implement or RunAgentStep.
    /// It is empty for an attempt and a night.
    /// </summary>
    public static bool TryOf(string name, out SpanKind kind, out string word)
    {
        var space = name.IndexOf(' ', StringComparison.Ordinal);
        var first = space < 0 ? name : name[..space];
        word = space < 0 ? "" : name[(space + 1)..];
        if (!Kinds.TryGetValue(first, out kind))
        {
            return false;
        }

        var standsAlone = kind is SpanKind.Attempt or SpanKind.Night;
        return standsAlone ? space < 0 : word.Length > 0;
    }
}

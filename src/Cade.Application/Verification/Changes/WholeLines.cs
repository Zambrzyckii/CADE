using System.Text;

namespace Cade.Application.Verification.Changes;

internal static class WholeLines
{
    public static string Within(IEnumerable<string> lines, int maxBytes, string marker) => Fit(lines, maxBytes, marker).Text;

    public static (string Text, bool Cut) Fit(IEnumerable<string> lines, int maxBytes, string marker)
    {
        var cut = false;
        var kept = new List<string>();
        var used = 0;
        foreach (var line in lines)
        {
            var size = Encoding.UTF8.GetByteCount(line) + (kept.Count == 0 ? 0 : 1);
            if (used + size > maxBytes)
            {
                kept.Add(marker);
                cut = true;
                break;
            }

            used += size;
            kept.Add(line);
        }

        return (string.Join('\n', kept), cut);
    }
}

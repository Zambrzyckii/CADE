using System.Text;

namespace Cade.Application.Verification;

internal static class WholeLines
{
    public static string Within(IEnumerable<string> lines, int maxBytes, string marker)
    {
        var kept = new List<string>();
        var used = 0;
        foreach (var line in lines)
        {
            var size = Encoding.UTF8.GetByteCount(line) + (kept.Count == 0 ? 0 : 1);
            if (used + size > maxBytes)
            {
                kept.Add(marker);
                break;
            }

            used += size;
            kept.Add(line);
        }

        return string.Join('\n', kept);
    }
}

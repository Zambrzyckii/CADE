using System.Text;

namespace Cade.Application.Verification.Checks;

internal sealed class OutputTail(int maxBytes)
{
    /// <summary>
    /// A UTF-8 continuation byte has the bit pattern 10xxxxxx, so a cut that starts on one would split a character.
    /// </summary>
    private const int ContinuationMask = 0xC0;
    private const int ContinuationMarker = 0x80;

    private readonly Queue<string> _lines = new();
    private long _bytes;

    /// <summary>
    /// <see cref="Size"/> counts a line break after every line and <see cref="ToString"/> writes none after the last.
    /// So the loop compares <see cref="_bytes"/> - 1, which is the byte length of the joined text.
    /// The last line stays even when it alone is over the limit, because <see cref="ToString"/> cuts to the tail.
    /// </summary>
    public void Add(string line)
    {
        _lines.Enqueue(line);
        _bytes += Size(line);
        while (_lines.Count > 1 && _bytes - 1 > maxBytes)
        {
            _bytes -= Size(_lines.Dequeue());
        }
    }

    public override string ToString()
    {
        var text = string.Join('\n', _lines);
        var bytes = Encoding.UTF8.GetBytes(text);
        if (bytes.Length <= maxBytes)
        {
            return text;
        }

        var start = bytes.Length - maxBytes;
        while ((bytes[start] & ContinuationMask) == ContinuationMarker)
        {
            start++;
        }

        return Encoding.UTF8.GetString(bytes, start, bytes.Length - start);
    }

    private static int Size(string line) => Encoding.UTF8.GetByteCount(line) + 1;
}

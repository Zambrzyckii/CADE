using System.Text;

namespace Cade.Application.Verification.Checks;

internal sealed class OutputTail(int maxBytes)
{
    private readonly Queue<string> _lines = new();
    private long _bytes;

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
        while ((bytes[start] & 0xC0) == 0x80)
        {
            start++;
        }

        return Encoding.UTF8.GetString(bytes, start, bytes.Length - start);
    }

    private static int Size(string line) => Encoding.UTF8.GetByteCount(line) + 1;
}

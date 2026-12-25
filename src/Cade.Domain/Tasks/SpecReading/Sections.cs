using static Cade.Domain.Tasks.TaskSpec;

namespace Cade.Domain.Tasks.SpecReading;

internal sealed class Sections
{
    private readonly Dictionary<string, List<List<string>>> _occurrences = new(StringComparer.Ordinal);

    public List<string> AddOccurrence(string name)
    {
        if (!_occurrences.TryGetValue(name, out var found))
        {
            found = [];
            _occurrences[name] = found;
        }

        List<string> lines = [];
        found.Add(lines);
        return lines;
    }

    public void TreatNoResponseAsEmpty()
    {
        foreach (var lines in _occurrences.Values.SelectMany(found => found))
        {
            if (lines.TrueForAll(line => line == NoResponse))
            {
                lines.Clear();
            }
        }
    }

    public int Occurrences(string name) => _occurrences.TryGetValue(name, out var found) ? found.Count : 0;

    public List<string>? FirstOccurrence(string name) =>
        _occurrences.TryGetValue(name, out var found) ? found[0] : null;

    public string? FirstLine(string name) => FirstOccurrence(name)?.FirstOrDefault();
}

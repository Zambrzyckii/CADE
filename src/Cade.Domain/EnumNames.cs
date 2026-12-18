namespace Cade.Domain;

public sealed class EnumNames<T>
    where T : struct, Enum
{
    private readonly Dictionary<T, string> _names;
    private readonly Dictionary<string, T> _values;

    public EnumNames(IReadOnlyDictionary<T, string> names)
    {
        var values = Enum.GetValues<T>();
        if (names.Count != values.Length || !values.All(names.ContainsKey))
        {
            throw new InvalidOperationException($"Every {typeof(T).Name} value needs exactly one name.");
        }

        var shared = names.GroupBy(pair => pair.Value, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        if (shared is not null)
        {
            throw new InvalidOperationException($"Two {typeof(T).Name} values share the name '{shared.Key}'.");
        }

        _names = names.ToDictionary();
        _values = names.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);
    }

    public string Name(T value) =>
        _names.TryGetValue(value, out var name)
            ? name
            : throw new ArgumentOutOfRangeException(nameof(value), value, $"Unknown {typeof(T).Name} value.");

    public T Parse(string name) =>
        TryParse(name, out var value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(name), name, $"Unknown {typeof(T).Name} name.");

    public bool TryParse(string name, out T value) => _values.TryGetValue(name, out value);
}

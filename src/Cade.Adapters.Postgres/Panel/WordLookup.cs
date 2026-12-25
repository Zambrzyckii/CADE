namespace Cade.Adapters.Postgres.Panel;

internal delegate bool WordLookup<T>(string word, out T value);

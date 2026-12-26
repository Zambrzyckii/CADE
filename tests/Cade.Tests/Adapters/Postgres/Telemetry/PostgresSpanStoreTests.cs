using Cade.Adapters.Postgres.Telemetry;
using Cade.Application.Telemetry;
using Dapper;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Adapters.Postgres.Telemetry;

[Trait("Category", "Postgres")]
public sealed class PostgresSpanStoreTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private PostgresTestDatabase _database = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _database = await PostgresTestDatabase.CreateAsync();

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private PostgresSpanStore Store() =>
        new(_database.DataSource, Options.Create(new SpanStoreOptions { RetentionDays = 30 }), new FixedClock(Noon));

    private static SpanRecord Span(string id, DateTimeOffset startedAt) => new(
        TraceId: "trace", SpanId: id, ParentSpanId: null, Name: "attempt", StartedAt: startedAt,
        Duration: TimeSpan.FromMilliseconds(10), Failed: false, Texts: new Dictionary<string, string>(),
        Numbers: new Dictionary<string, double>(), Marks: []);

    private async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, object? args = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return [.. await connection.QueryAsync<T>(sql, args)];
    }

    private Task<IReadOnlyList<string>> StoredIdsAsync() => QueryAsync<string>("select span_id from spans order by span_id");

    private async Task InsertOldRowAsync(string id, int age)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(
            """
            insert into spans (trace_id, span_id, name, started_at, duration_ms, failed, attributes, events)
            values ('trace', @id, 'attempt', now() - make_interval(days => @age), 0, false, '{}', '[]')
            """,
            new { id, age });
    }

    [Fact]
    public async Task A_batch_becomes_one_row_for_each_span()
    {
        var started = Noon.AddMilliseconds(123);
        var parent = Span("a", started) with
        {
            Duration = TimeSpan.FromMilliseconds(1500),
            Texts = new Dictionary<string, string> { ["cade.task.id"] = "one" },
        };
        var child = Span("b", started.AddMilliseconds(250)) with
        {
            ParentSpanId = "a",
            Name = "step RunAgentStep",
            Failed = true,
            Texts = new Dictionary<string, string> { ["cade.step"] = "RunAgentStep" },
            Numbers = new Dictionary<string, double> { ["cade.run.cost_usd"] = 0.35 },
            Marks = [new SpanMark("first-output", started.AddMilliseconds(400))],
        };

        await Store().StoreAsync([parent, child], Ct);

        var rows = await QueryAsync<SpanSelectRow>(
            """
            select trace_id, span_id, parent_span_id, name, started_at, duration_ms, failed, attributes::text as attributes,
                events::text as events
            from spans order by span_id
            """);
        var stored = rows.Select(SpanJson.Read).ToList();
        Assert.Equal(2, stored.Count);
        AssertSame(parent, stored[0]);
        AssertSame(child, stored[1]);
        Assert.Equal(
            ["number"],
            await QueryAsync<string>("select jsonb_typeof(attributes->'cade.run.cost_usd') from spans where span_id = 'b'"));
    }

    [Fact]
    public async Task A_span_that_comes_twice_stays_one_row()
    {
        var store = Store();
        var span = Span("a", Noon);
        await store.StoreAsync([span], Ct);

        await store.StoreAsync([span], Ct);

        Assert.Equal(["a"], await StoredIdsAsync());
    }

    [Fact]
    public async Task Old_rows_go_with_the_first_batch_of_a_day()
    {
        var store = Store();
        await InsertOldRowAsync("40-days", age: 40);
        await InsertOldRowAsync("20-days", age: 20);

        await store.StoreAsync([Span("first", DateTimeOffset.UtcNow)], Ct);

        Assert.Equal(["20-days", "first"], await StoredIdsAsync());

        await InsertOldRowAsync("50-days", age: 50);
        await store.StoreAsync([Span("second", DateTimeOffset.UtcNow)], Ct);

        Assert.Equal(["20-days", "50-days", "first", "second"], await StoredIdsAsync());
    }

    private static void AssertSame(SpanRecord expected, SpanRecord actual)
    {
        Assert.Equal(expected.TraceId, actual.TraceId);
        Assert.Equal(expected.SpanId, actual.SpanId);
        Assert.Equal(expected.ParentSpanId, actual.ParentSpanId);
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.StartedAt, actual.StartedAt);
        Assert.Equal(expected.Duration, actual.Duration);
        Assert.Equal(expected.Failed, actual.Failed);
        Assert.Equal(expected.Texts, actual.Texts);
        Assert.Equal(expected.Numbers, actual.Numbers);
        Assert.Equal(expected.Marks, actual.Marks);
    }
}

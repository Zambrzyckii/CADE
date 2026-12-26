using Cade.Adapters.Postgres.Panel.Timelines;
using Cade.Adapters.Postgres.Telemetry;
using Cade.Application.Panel.Timelines;
using Cade.Application.Telemetry;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Adapters.Postgres.Panel.Timelines;

[Trait("Category", "Postgres")]
public sealed class PostgresSpanQueriesTests : IAsyncLifetime
{
    private const string FirstRun = "one-20261210120000";
    private const string SecondRun = "two-20261210120000";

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

    private static SpanRecord Span(string trace, string id, int second, params (string Name, string Text)[] texts) => new(
        TraceId: trace, SpanId: id, ParentSpanId: null, Name: "attempt", StartedAt: Noon.AddSeconds(second),
        Duration: TimeSpan.FromMilliseconds(10), Failed: false,
        Texts: texts.ToDictionary(text => text.Name, text => text.Text), Numbers: new Dictionary<string, double>(), Marks: []);

    private Task StoreAsync(params SpanRecord[] spans) =>
        new PostgresSpanStore(_database.DataSource, Options.Create(new SpanStoreOptions()), new FixedClock(Noon))
            .StoreAsync(spans, Ct);

    private async Task<IEnumerable<string>> FoundAsync(string[] runs, string? task, DateOnly[] nights)
    {
        var search = new SpanSearch(
            Runs: [.. runs.Select(RunId.Parse)], Task: task is null ? null : TaskId.Parse(task), Nights: nights);
        var spans = await new PostgresSpanQueries(_database.DataSource).ListTracesAsync(search, Ct);
        return spans.Select(span => span.SpanId);
    }

    [Fact]
    public async Task Every_trace_the_search_picks_is_read_whole()
    {
        await StoreAsync(
            Span("first", "run-of-one", second: 3, ("cade.run.id", FirstRun)),
            Span("first", "attempt-of-one", second: 1, ("cade.task.id", "one")),
            Span("second", "run-of-two", second: 2, ("cade.run.id", SecondRun)),
            Span("third", "night", second: 0, ("cade.night", "2026-12-09")));
        DateOnly[] night = [new(2026, 12, 9)];

        Assert.Equal(["attempt-of-one", "run-of-one"], await FoundAsync(runs: [], task: "one", nights: []));
        Assert.Equal(["run-of-two"], await FoundAsync(runs: [SecondRun], task: null, nights: []));
        Assert.Equal(["night"], await FoundAsync(runs: [], task: null, nights: night));
        Assert.Equal(
            ["night", "attempt-of-one", "run-of-two", "run-of-one"],
            await FoundAsync(runs: [SecondRun], task: "one", nights: night));
        Assert.Empty(await FoundAsync(runs: [], task: null, nights: []));
    }
}

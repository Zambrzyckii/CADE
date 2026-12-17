using System.Globalization;
using System.Runtime.Versioning;
using Cade.Adapters.Postgres;
using Cade.Adapters.Postgres.Outbox;
using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Application.Tasks;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cade.Tests.Support;

[SupportedOSPlatform("linux")]
internal sealed class PipelineFixture : IAsyncDisposable
{
    public const string Owner = "w1";

    private readonly PostgresTestDatabase _database;

    private PipelineFixture(RunScenario scenario, PostgresTestDatabase database)
    {
        Scenario = scenario;
        _database = database;
    }

    public RunScenario Scenario { get; }

    public ITaskQueue Queue => Scenario.Services.GetRequiredService<ITaskQueue>();

    public TaskPipeline Pipeline => Scenario.Services.GetRequiredService<TaskPipeline>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<PipelineFixture> CreateAsync(RunScenario scenario, Action<IServiceCollection>? configure = null)
    {
        PostgresTestDatabase database;
        try
        {
            database = await PostgresTestDatabase.CreateAsync();
        }
        catch
        {
            await scenario.DisposeAsync();
            throw;
        }

        scenario.ConfigureServices(services =>
        {
            services.AddPostgres(new ConfigurationBuilder().Build());
            services.AddSingleton(database.DataSource);
            configure?.Invoke(services);
        });
        return new PipelineFixture(scenario, database);
    }

    public PipelineFixture WithVerifiers(string json)
    {
        Scenario.WithVerifiers(json);
        return this;
    }

    public static string RunIdOf(string slug) => RunId.For(TaskId.Parse(slug), RunScenario.Now).Value;

    public static string FixRunIdOf(string slug, int sequence) =>
        RunId.For(TaskId.Parse(slug), RunScenario.Now, RunKind.Fix, sequence).Value;

    public Task EnqueueAsync(string slug, string repository = "test/sample") =>
        Queue.EnqueueAsync(
            new NewTask(
                TaskSource.File, slug, TaskSpec.Parse(TaskId.Parse(slug), RunScenario.ValidTask, slug),
                RepositoryId.Parse(repository), BranchName.Parse("main"), 0),
            Ct);

    public Task EnqueueIssueTaskAsync(int number, string markdown, IReadOnlyList<string> labels)
    {
        var slug = IssueTaskIds.For("sample", number);
        return Queue.EnqueueAsync(
            new NewTask(
                TaskSource.GitHubIssue, $"test/sample#{number}", TaskSpec.Parse(slug, markdown, slug.Value),
                RepositoryId.Parse("test/sample"), BranchName.Parse("main"), 0)
            {
                IssueNumber = number,
                Labels = labels,
            },
            Ct);
    }

    public async Task<Claim> ClaimAsync() =>
        await Queue.ClaimAsync(Owner, TimeSpan.FromSeconds(60), Ct) ?? throw new InvalidOperationException("Nothing was claimed.");

    public async Task<Claim> EnqueueAndClaimAsync(string slug, string repository = "test/sample")
    {
        await EnqueueAsync(slug, repository);
        return await ClaimAsync();
    }

    public async Task<T?> Scalar<T>(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.ExecuteScalarAsync<T>(sql, parameters);
    }

    public async Task<IReadOnlyList<string>> Strings(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return [.. await connection.QueryAsync<string>(sql, parameters)];
    }

    public async Task Execute(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(sql, parameters);
    }

    public async Task<IReadOnlyList<StoredAction>> ActionsAsync()
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        var rows = await connection.QueryAsync<ActionRow>("select seq, type, payload::text as payload from outbox_actions order by seq");
        return [.. rows.Select(row =>
        {
            var type = OutboxActionTypeNames.Parse(row.Type);
            var key = row.Seq.ToString(CultureInfo.InvariantCulture);
            return new StoredAction(row.Seq, type, OutboxPayloadCodec.Deserialize(key, type, row.Payload));
        })];
    }

    public async ValueTask DisposeAsync()
    {
        await Scenario.DisposeAsync();
        await _database.DisposeAsync();
    }

    public sealed record StoredAction(int Seq, OutboxActionType Type, object Payload);

    private sealed class ActionRow
    {
        public int Seq { get; set; }

        public string Type { get; set; } = "";

        public string Payload { get; set; } = "";
    }
}

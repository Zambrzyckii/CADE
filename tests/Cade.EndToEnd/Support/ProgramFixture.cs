using System.Runtime.Versioning;
using Dapper;
using LibGit2Sharp;

namespace Cade.EndToEnd.Support;

/// <summary>
/// The worker program with a database, a remote and a stand-in for GitHub of its own.
/// A worker removes every sandbox on the host when it starts, so the fixture refuses to begin beside one.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class ProgramFixture : IAsyncDisposable
{
    private readonly RunScenario _scenario = RunScenario.InDocker();
    private readonly TestCertificate _certificate = TestCertificate.Create();
    private readonly TempDir _home = new();
    private PostgresTestDatabase? _database;
    private GitHubStandIn? _gitHub;
    private WorkerProgram? _program;

    private ProgramFixture()
    {
    }

    public StandInRepository GitHub => Started(_gitHub).Repository;

    public IReadOnlyCollection<string> UnansweredRequests => Started(_gitHub).Problems;

    public IEnumerable<string> LoggedErrors => Started(_program).Output.Where(IsError);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<ProgramFixture> CreateAsync()
    {
        DockerTestEnvironment.Require(TestImages.FakeClaude);
        await RequireNoSandboxAsync();
        var fixture = new ProgramFixture();
        try
        {
            fixture._scenario.PublishSeed();
            fixture._database = await PostgresTestDatabase.CreateAsync(migrate: false);
            fixture._gitHub = await GitHubStandIn.StartAsync(fixture._scenario.Remote, fixture._certificate, Ct);
            return fixture;
        }
        catch
        {
            await fixture.DisposeAsync();
            throw;
        }
    }

    public void StartWorker()
    {
        var (database, gitHub) = (Started(_database), Started(_gitHub));
        var environment = WorkerEnvironment.For(_scenario, database, gitHub.BaseAddress, _certificate, _home);
        _program = WorkerProgram.Start(environment, _home.Path);
    }

    public Task<int> StopWorkerAsync() => Started(_program).StopAsync(Ct);

    public async Task<StandInItem> WaitForItemAsync(Func<StandInItem, bool> condition, string what, TimeSpan limit)
    {
        StandInItem? found = null;
        var find = () =>
        {
            found = GitHub.Items.FirstOrDefault(condition);
            return Task.FromResult(found is not null);
        };
        await WaitUntilAsync(find, what, limit);
        return found!;
    }

    public Task WaitForRowAsync(string sql, string row, TimeSpan limit) =>
        WaitUntilAsync(async () => (await StringsAsync(sql)).Contains(row), $"The row '{row}'", limit);

    public async Task<IReadOnlyList<string>> StringsAsync(string sql)
    {
        await using var connection = await Started(_database).DataSource.OpenConnectionAsync(Ct);
        return [.. await connection.QueryAsync<string>(sql)];
    }

    public string FileOn(string branch, string path)
    {
        using var remote = new Repository(_scenario.Remote.Path);
        return ((Blob)remote.Branches[branch].Tip[path].Target).GetContentText();
    }

    // Runs in the order from the bottom up, and each step runs although one before it failed.
    public async ValueTask DisposeAsync()
    {
        await using var scenario = _scenario;
        using var home = _home;
        using var certificate = _certificate;
        await using var database = _database;
        await using var gitHub = _gitHub;
        if (_program is not null)
        {
            await _program.DisposeAsync();
            await SandboxLeftovers.RemoveRunsOfAsync("sample-issue-1", CancellationToken.None);
        }
    }

    // The console logger starts the line of an entry with its level.
    private static bool IsError(string line) =>
        line.StartsWith("fail:", StringComparison.Ordinal) || line.StartsWith("crit:", StringComparison.Ordinal);

    private static T Started<T>(T? part) where T : class =>
        part ?? throw new InvalidOperationException($"The fixture has no {typeof(T).Name} yet.");

    // The guard asks the local Docker, and the program could be sent to another one.
    private static async Task RequireNoSandboxAsync()
    {
        if (Environment.GetEnvironmentVariable("DOCKER_HOST") is { Length: > 0 })
        {
            throw new InvalidOperationException("Unset DOCKER_HOST. This test starts a worker only on the local Docker.");
        }

        var found = await SandboxLeftovers.FindAsync(Ct);
        if (found.Count > 0)
        {
            throw new InvalidOperationException(
                "This test starts a worker, which removes every sandbox and run network on the host. "
                + $"End the runs that they belong to first, or remove them: {string.Join(", ", found)}.");
        }
    }

    // Ends before its limit when the program is gone, the stand-in could not answer or the task waits for a person.
    private async Task WaitUntilAsync(Func<Task<bool>> condition, string what, TimeSpan limit)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(limit);
        while (UnansweredRequests.Count > 0 || !await condition())
        {
            var tasks = await TasksAsync();
            var isStuck = Started(_program).HasExited || UnansweredRequests.Count > 0 || tasks.Contains(" needs_human ");
            if (isStuck || deadline.IsCancellationRequested)
            {
                string[] report = [$"{what} did not come.", tasks, .. UnansweredRequests, .. Started(_program).Output.TakeLast(40)];
                Assert.Fail(string.Join('\n', report));
            }

            await Task.Delay(100, Ct);
        }
    }

    // The program creates the tables itself, so they are missing at first.
    private async Task<string> TasksAsync()
    {
        var hasTables = await StringsAsync("select 'yes' where to_regclass('public.tasks') is not null");
        return hasTables.Count == 0
            ? "no tasks"
            : string.Join('\n', await StringsAsync("select concat_ws(' ', slug, status, status_reason, '') from tasks"));
    }
}

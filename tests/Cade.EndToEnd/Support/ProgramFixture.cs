using System.Diagnostics;
using System.Runtime.Versioning;
using Dapper;
using Docker.DotNet;
using LibGit2Sharp;

namespace Cade.EndToEnd.Support;

/// <summary>
/// The worker program with a database, a remote and a stand-in for GitHub of its own.
/// A worker removes every sandbox on the host when it starts, so the fixture refuses to start one beside another.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class ProgramFixture : IAsyncDisposable
{
    // The program inherits nothing, so it always asks this one.
    private static readonly Uri LocalDocker = new("unix:///var/run/docker.sock");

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

    private IReadOnlyCollection<string> UnansweredRequests => Started(_gitHub).Problems;

    private IReadOnlyCollection<string> Output => Started(_program).Output;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<ProgramFixture> CreateAsync()
    {
        DockerTestEnvironment.Require(TestImages.FakeClaude);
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

    public async Task StartWorkerAsync()
    {
        var (database, gitHub) = (Started(_database), Started(_gitHub));
        var environment = WorkerEnvironment.For(_scenario, database, gitHub.BaseAddress, _certificate, _home);
        await RequireToBeAloneAsync();
        _program = WorkerProgram.Start(environment, _home.Path);
    }

    // Stops the program as systemd does. It must end with exit code 0 and must have logged no problem on its way.
    public async Task StopWorkerAsync()
    {
        var exitCode = await Started(_program).StopAsync(Ct);
        if (exitCode != 0)
        {
            await FailAsync($"The end with exit code 0 did not come, the program answered '{exitCode}'.");
        }

        var hasLevels = Output.Any(line => line.StartsWith("info:", StringComparison.Ordinal));
        Assert.True(hasLevels, "The program logged no line with the level info, so a logged problem would go unseen.");
        string[] problems = [.. UnansweredRequests, .. LoggedProblems()];
        Assert.True(problems.Length == 0, $"The program met problems:\n{string.Join('\n', problems)}");
    }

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
        if (_program is null)
        {
            return;
        }

        try
        {
            await _program.DisposeAsync();
        }
        finally
        {
            await SandboxLeftovers.RemoveRunsOfAsync("sample-issue-1", CancellationToken.None);
        }
    }

    private static T Started<T>(T? part) where T : class =>
        part ?? throw new InvalidOperationException($"The fixture has no {typeof(T).Name} yet.");

    // An idle worker has no sandbox yet and could start one at any moment, so its process counts too.
    private static async Task RequireToBeAloneAsync()
    {
        using var docker = new DockerClientBuilder().Build();
        if (docker.Options.Endpoint != LocalDocker)
        {
            throw new InvalidOperationException(
                $"This test starts a worker on {LocalDocker}, but the tests ask {docker.Options.Endpoint}. "
                + "Unset DOCKER_HOST and DOCKER_CONTEXT and select the default context.");
        }

        var workers = Process.GetProcessesByName(WorkerProgram.Name).Select(process => $"process {process.Id}");
        string[] found = [.. workers, .. await SandboxLeftovers.FindAsync(Ct)];
        if (found.Length > 0)
        {
            throw new InvalidOperationException(
                "This test starts a worker, which removes every sandbox and run network on the host. "
                + $"End these workers and runs first: {string.Join(", ", found)}.");
        }
    }

    // The console logger starts an entry with its level and indents the scope, the message and the exception below it.
    private IEnumerable<string> LoggedProblems()
    {
        string[] levels = ["warn:", "fail:", "crit:"];
        var isProblem = false;
        foreach (var line in Output)
        {
            if (!line.StartsWith(' '))
            {
                isProblem = levels.Any(level => line.StartsWith(level, StringComparison.Ordinal));
            }

            if (isProblem)
            {
                yield return line;
            }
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
                await FailAsync($"{what} did not come.");
            }

            await Task.Delay(100, Ct);
        }
    }

    // Leaves the frames of a stack trace out, because a long one would push its message out of the report.
    private async Task FailAsync(string what)
    {
        var lines = Output.Where(line => !line.TrimStart().StartsWith("at ", StringComparison.Ordinal)).TakeLast(40);
        string[] report = [what, await TasksAsync(), .. UnansweredRequests, .. lines];
        Assert.Fail(string.Join('\n', report));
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
